// The UI only reads status. Audio runs on the AudioWorklet rendering thread.
let current, status = 'idle', gain = 100, bufferMs = 10, custom = false;
let opus, savedKbps = 0;
const validBuffer = ms => Number.isInteger(ms) && ms >= 0 && ms <= 200 && ms % 5 === 0;
try {
    savedKbps = Number(localStorage.getItem('ars.kbps')) || 0;
    const saved = JSON.parse(localStorage.getItem('ars.playback'));
    if (saved && validBuffer(saved.ms)) {
        bufferMs = saved.ms;
        custom = saved.custom === true;
    }
} catch { /* Private browsing can disable settings storage. */ }
export function state() { return status; }
export function peak() { return current?.peak ?? 0; }
export function buffer() { return bufferMs; }
export function isCustom() { return custom; }
export function quality() { return Number.isSafeInteger(savedKbps) && savedKbps > 0 && savedKbps <= 1536 ? savedKbps : 0; }
export function setQuality(kbps) {
    savedKbps = kbps;
    try { localStorage.setItem('ars.kbps', String(kbps)); } catch { /* Session only. */ }
}
export function setBuffer(ms, manual) {
    if (!validBuffer(ms)) return;
    bufferMs = ms;
    custom = manual;
    current?.node?.port.postMessage({bufferMs});
    try { localStorage.setItem('ars.playback', JSON.stringify({ms,custom})); } catch { /* Session only. */ }
}
export function volume(v) { gain = v; if (current?.gain) current.gain.gain.value = v/100; }
export function mute(value) { current?.mic?.getAudioTracks().forEach(t => t.enabled = !value); }
export function stop(reason) {
    const s = current;
    current = null;
    status = reason ? 'failed|' + reason : 'idle';
    if (!s) return;
    clearInterval(s.timer);
    if (s.worker) {
        s.worker.postMessage({close:true});
        setTimeout(()=>s.worker.terminate(),500);
    }
    s.peer?.close();
    s.mic?.getTracks().forEach(t => t.stop());
    s.node?.disconnect();
    s.ctx?.close().catch(()=>{});
}
addEventListener('pagehide', () => stop());

async function offer(s) {
    try {
        const pc = s.peer = new RTCPeerConnection({iceServers: []});
        const dc = pc.createDataChannel('audio', {ordered:false,maxRetransmits:0});
        // RTCDataChannel is transferable only before yielding to the event loop.
        // Older browsers without support use the isolated WebSocket path instead.
        s.worker.postMessage({channel:dc},[dc]);
        await pc.setLocalDescription(await pc.createOffer());
        await until(() => pc.iceGatheringState === 'complete',1200);
        return pc.localDescription.sdp;
    } catch { return 'ws'; }
}
async function until(ready,limit) {
    const end = performance.now()+limit;
    while (!ready() && performance.now()<end) await new Promise(resolve => setTimeout(resolve,30));
    return ready();
}
async function signal(s, message) {
    if (s !== current) return;
    if (message.startsWith('code ')) { status='code|'+message.slice(5); return; }
    if (message === 'denied') { stop('对方未同意连接。'); return; }
    if (message === 'disabled') { stop('共享端未开启对应的音频方向，请检查路由。'); return; }
    if (message === 'audio-busy') { stop('共享端的音频设备正被占用。请在电脑上关闭独占音频的应用或更换设备后重连。'); return; }
    if (message === 'approved') {
        status='working';
        const local = await offer(s);
        if (s === current) s.worker.postMessage({send:local});
        return;
    }
    if (message === 'ws' || message.startsWith('v=0')) {
        let ready = false;
        if (message !== 'ws') {
            try {
                await s.peer.setRemoteDescription({type:'answer',sdp:message});
                ready = await until(() => s.open,3200);
            } catch { /* WSS is already authenticated and approved. */ }
        }
        if (s === current) s.worker.postMessage({send:ready ? 'rtc' : 'ws'});
        return;
    }
    if (!message.startsWith('start ')) return;
    s.direct=message==='start rtc';
    if (!s.direct) s.peer?.close();
    s.live=true;
    const label=s.direct?'WebRTC':'WSS';
    status='live|'+label;
    s.node.port.onmessage = ({data}) => {
        if (s !== current) return;
        if (typeof data === 'number') s.peak=data;
    };
    s.node.connect(s.gain).connect(s.ctx.destination);
    if (s.mic) s.ctx.createMediaStreamSource(s.mic).connect(s.node);
    s.timer=setInterval(async()=>{
        if (!s.direct || s !== current) return;
        try {
            const report=await s.peer.getStats();
            report.forEach(stat=>{
                if (stat.type==='candidate-pair' && stat.nominated && stat.currentRoundTripTime && s===current)
                    s.worker.postMessage({send:new Int32Array([Math.round(stat.currentRoundTripTime*1000)])});
            });
        } catch { /* A missing estimate must not interrupt playback. */ }
    },1500);
}

export async function connect(mode, kbps = 128) {
    stop();
    const s = current = {};
    status='working';
    try {
        const ctx = s.ctx = new AudioContext({latencyHint:'interactive',sampleRate:48000});
        await ctx.resume();
        if (s !== current) return;
        if (ctx.sampleRate !== 48000) throw new Error('sample rate');
        let codec = null;
        if (kbps !== 1536) {
            try {
                // Compile once, before capture starts. The worker and worklet
                // share compiled code but have independent, fixed-size memory.
                const [module] = await Promise.all([
                    opus ?? WebAssembly.compileStreaming(fetch('/opus.wasm')),
                    ctx.audioWorklet.addModule('/opus.js')
                ]);
                if (s !== current) return;
                codec = opus = module;
            } catch {
                if (s === current) stop('无法加载 Opus，请重试或选择 PCM。');
                return;
            }
        }
        if (mode !== 'listen') {
            const mic = await navigator.mediaDevices.getUserMedia({audio:{channelCount:1,echoCancellation:mode==='duplex'}});
            if (s !== current) {mic.getTracks().forEach(t=>t.stop());return;}
            s.mic=mic;
            mic.getAudioTracks().forEach(track => track.onended=()=>{
                if(s===current)stop('请允许浏览器使用麦克风。');
            });
        }
        await ctx.audioWorklet.addModule('./processor.js');
        if (s !== current) return;
        const deviceFrames = Math.round(ctx.baseLatency * ctx.sampleRate) || 0;
        s.node=new AudioWorkletNode(ctx,'relay-pcm',{
            outputChannelCount:[2], processorOptions:{mode,bufferMs,kbps,codec,deviceFrames}
        });
        s.gain=ctx.createGain();
        s.gain.gain.value=gain/100;
        const {port1, port2} = new MessageChannel();
        const worker = s.worker = new Worker('/transport.js');
        worker.onmessage = ({data}) => {
            if (s!==current) return;
            if (data.open) s.open=true;
            if (data.closed) stop('连接已关闭，请检查共享端并重试。');
            if (data.message) signal(s,data.message).catch(()=>{ if(s===current)stop('协商失败，请重新连接。'); });
        };
        worker.onerror=()=>{if(s===current)stop('浏览器音频处理出错。');};
        s.node.port.postMessage({port:port1},[port1]);
        worker.postMessage({mode,kbps,codec,port:port2},[port2]);
        s.node.onprocessorerror=()=>{if(s===current)stop('浏览器音频处理出错。');};
    } catch (e) {
        console.error(e);
        if (s===current)stop(e.name==='NotAllowedError'?'请允许浏览器使用麦克风。':'无法开启音频，请检查浏览器、麦克风及证书。');
    }
}
