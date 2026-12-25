// Exercise the shipped AudioWorklet and Worker with deterministic ports. No devices,
// permissions, running audio service or browser-specific test framework are required.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

function source(name) {
    return readFileSync(new URL('../../src/Browser/wwwroot/' + name, import.meta.url), 'utf8');
}

const module = new WebAssembly.Module(readFileSync(new URL('../../src/Browser/wwwroot/opus.wasm', import.meta.url)));
const opusScope = {};
runInNewContext(source('opus.js'), opusScope);
const { RelayOpus } = opusScope;

function packet(id, value, frames = 240) {
    const frame = new ArrayBuffer(4 + frames * 4);
    new DataView(frame).setUint32(0, id, true);
    const pcm = new Int16Array(frame, 4);
    for (let i = 0; i < pcm.length; i += 2) {
        pcm[i] = value;
        pcm[i + 1] = -value;
    }
    return frame;
}

function processor(mode, bufferMs = 0, kbps = 1536, deviceFrames = 0) {
    let Processor;
    const levels = [];
    runInNewContext(source('processor.js'), {
        RelayOpus,
        AudioWorkletProcessor: class { port = { postMessage(value) { levels.push(value); } }; },
        registerProcessor(name, cls) {
            assert.equal(name, 'relay-pcm');
            Processor = cls;
        }
    });
    const audio = new Processor({ processorOptions: { mode, bufferMs, kbps, deviceFrames, codec: kbps === 1536 ? null : module } });
    const outgoing = [];
    const port = { postMessage(data) { outgoing.push(data); } };
    audio.port.onmessage({data:{port}});
    return {
        outgoing, levels,
        setBuffer(ms) { audio.port.onmessage({ data: { bufferMs: ms } }); },
        get target() { return audio.target; },
        get playoutTarget() { return audio.playoutTarget(); },
        push(data) { port.onmessage({data}); },
        render(count, mic = 0) {
            const left = new Float32Array(count * 128), right = new Float32Array(count * 128);
            for (let i = 0; i < count; i++) {
                const at = i * 128;
                assert.ok(audio.process([[new Float32Array(128).fill(mic)]],
                    [[left.subarray(at, at+128),right.subarray(at, at+128)]]));
            }
            return {left, right};
        }
    };
}

test('ShortMicrophoneTransientsDecayVisuallyWithoutChangingAudio', () => {
    const mic = processor('mic');
    mic.render(1, .8);
    const silent = mic.render(400, 0);
    assert.ok(mic.levels[0] > .79);
    assert.ok(mic.levels[3] > .3 && mic.levels[3] < mic.levels[0]);
    assert.equal(mic.levels.at(-1), 0);
    assert.ok(silent.left.every(x => x === 0));
    assert.ok(mic.outgoing.slice(1).every(buf => new Int16Array(buf,4).every(sample => sample === 0)));
});

test('WasmOpusPreservesThePacketClockAndDecodesEveryBitrate', () => {
    let prior = 0;
    for (const kbps of [10,24,32,64,96,128,160,256,450]) {
        const encoder = new RelayOpus(module, kbps, true);
        const audio = processor('duplex', 10, kbps);
        const frames = kbps === 10 ? 960 : 240;
        assert.equal(encoder.frames, frames);
        assert.equal(audio.target, 2);
        audio.setBuffer(kbps === 10 ? 80 : 20);
        assert.equal(audio.target, 4);
        const packets = [];
        let bytes = 0;
        for (let seq = 0; seq < 48000 / frames; seq++) {
            const data = new ArrayBuffer(frames * 4 + 4);
            new DataView(data).setUint32(0,seq,true);
            const pcm = new Int16Array(data,4);
            for (let i = 0; i < frames; i++)
                pcm[2*i] = pcm[2*i+1] = 10000 * Math.sin(i * Math.PI / 24);
            const compressed = encoder.encode(data);
            assert.equal(new DataView(compressed).getUint32(0,true),seq);
            assert.ok(compressed.byteLength > 4 && compressed.byteLength <= 964);
            bytes += compressed.byteLength - 4;
            packets.push(compressed);
        }
        const actual = bytes * 8 / 1000;
        assert.ok(actual > prior && actual > kbps * .6 && actual < kbps * 1.4, kbps + ' got ' + actual);
        prior = actual;
        // Out-of-order arrivals, a duplicate and a gap exercise the real Wasm
        // decoder's in-order state and packet loss concealment.
        for (const i of [0,2,1,2,4]) audio.push(packets[i]);
        const {left, right} = audio.render(Math.ceil(frames * 4 / 128), .4);
        for (const channel of [left, right]) {
            assert.ok(channel.every(Number.isFinite));
            for (let i = 1; i <= 3; i++)
                assert.ok(channel.subarray(i * frames, (i + 1) * frames).some(x => Math.abs(x) > .025),
                    'silent output at ' + kbps + ' kbps, frame ' + i);
        }
        assert.equal(audio.outgoing.length, 4);
        assert.equal(audio.outgoing[0].byteLength, 4 + 4 * frames);
    }
});

test('BusyHostStopsTheMicrophoneAndKeepsItsMessageAfterDisconnect', async () => {
    let worker, stopped = 0;
    const world = {
        addEventListener(){}, clearInterval(){}, setTimeout(){},
        AudioContext: class {
            sampleRate = 48000;
            audioWorklet = { async addModule(){} };
            resume(){} async close(){}
            createGain(){ return {gain:{}}; }
        },
        AudioWorkletNode: class { port = {postMessage(){}}; disconnect(){} },
        MessageChannel: class {},
        Worker: class { constructor(){ worker=this; } postMessage(){} },
        navigator:{mediaDevices:{async getUserMedia(){
            const track = {stop(){stopped++;}};
            return {getAudioTracks:()=>[track], getTracks:()=>[track]};
        }}}
    };
    runInNewContext(source('audio.js').replaceAll('export ',''), world);
    await world.connect('mic',1536);
    worker.onmessage({data:{message:'audio-busy'}});
    worker.onmessage({data:{closed:true}});
    assert.match(world.state(), /^failed\|共享端的音频设备正被占用/);
    assert.equal(stopped,1);
});

test('WebPreferencesSurviveReconnectAndHandleMissingStorage', () => {
    const saved = new Map();
    const read = (denied=false) => {
        const world = {
            localStorage: {
                getItem(key) { if (denied) throw Error('private'); return saved.get(key) ?? null; },
                setItem(key,value) { if (denied) throw Error('private'); saved.set(key,value); }
            },
            addEventListener(){}
        };
        runInNewContext(source('audio.js').replaceAll('export ',''), world);
        return world;
    };
    const a = read();
    assert.equal(a.buffer(),10);
    a.setBuffer(100,true);
    a.setQuality(450);
    const b = read();
    assert.equal(b.quality(),450);
    assert.equal(b.buffer(),100);
    assert.equal(b.isCustom(),true);
    b.setBuffer(0,false);
    b.setBuffer(99,true);
    assert.equal(read().buffer(),0);
    const c = read(true);
    assert.equal(c.buffer(),10);
    c.setBuffer(200,true);
    c.setQuality(1536);
    assert.equal(c.quality(),1536);
    assert.equal(c.buffer(),200);
});

function preferences(saved, blocked = false) {
    const page = {
        localStorage: {
            getItem(key) { if (blocked) throw Error(); return saved.get(key) ?? null; },
            setItem(key, value) { if (blocked) throw Error(); saved.set(key, value); }
        }
    };
    runInNewContext(source('appearance.js').replaceAll('export ',''), page);
    return page;
}

test('UpdateChecksRequireAnExplicitBrowserPreference', () => {
    const saved = new Map();
    const prefs = preferences(saved);
    assert.equal(prefs.updates(), '');
    for (const value of ['{}', 'broken', 'null', '{"Disabled":"false"}', '{"Latest":"1.0.0"}']) {
        saved.set('ars.updates', value);
        assert.equal(prefs.updates(), '');
    }
    for (const disabled of [false, true]) {
        const value = JSON.stringify({ Disabled: disabled, Latest: '1.0.0', Dismissed: '1.0.0' });
        assert.equal(prefs.saveUpdates(value), true);
        prefs.save('iris', false, true);
        assert.equal(preferences(saved).updates(), value);
        const privatePage = preferences(saved, true);
        assert.equal(privatePage.updates(), '');
        assert.equal(privatePage.saveUpdates(value), false);
    }
});

test('AppearanceSurvivesReloadAndFallsBackWhenStorageIsInvalidOrBlocked', () => {
    const saved = new Map([['ars.kbps','450']]);
    const load = blocked => preferences(saved, blocked);
    const prefs = load();
    assert.equal(prefs.theme(), '');
    assert.equal(prefs.dark(), true);
    assert.equal(prefs.reduced(), false);
    prefs.save('iris', false, true);
    const next = load();
    assert.equal(next.theme(), 'iris');
    assert.equal(next.dark(), false);
    assert.equal(next.reduced(), true);
    const privatePage = load(true);
    privatePage.save('rose', true, false);
    assert.equal(privatePage.theme(), 'rose');
    assert.equal(load().theme(), 'iris');
    assert.equal(saved.get('ars.kbps'), '450');
    for (const bad of ['broken', 'null', '{"key":123,"dark":"false","reduced":"true"}']) {
        saved.set('ars.appearance', bad);
        const missing = load();
        assert.equal(missing.theme(), '');
        assert.equal(missing.dark(), true);
        assert.equal(missing.reduced(), false);
    }
});

test('AllCustomAndPresetQueuesRespectTheirPreroll', () => {
    for (let frames = 1; frames <= 40; frames++) {
        const audio = processor('listen', frames * 5);
        for (let i = 0; i < frames - 1; i++) audio.push(packet(i, 7000));
        assert.ok(audio.render(1).left.every(x => x === 0));
        audio.push(packet(frames - 1, 7000));
        if (frames === 1) assert.ok(audio.render(1).left.every(x => x === 0));
        assert.equal(audio.render(1).left[10] * 32768, 7000);
        audio.render(frames * 2);
        assert.equal(audio.target, frames);
    }
});

test('ChangingBufferReprimesTrimsAndReturnsToAutoWithoutResettingThePort', () => {
    const audio = processor('duplex', 5);
    audio.push(packet(0, 9000));
    audio.render(1);
    assert.equal(audio.render(1).left[20] * 32768, 9000);
    audio.setBuffer(100);
    for (let i = 1; i < 15; i++) audio.push(packet(i, i * 1000));
    assert.ok(audio.render(1).left.every(x => x === 0));
    audio.setBuffer(201);
    audio.setBuffer(21);
    assert.equal(audio.target, 20);
    audio.setBuffer(10);
    assert.equal(audio.render(1).left[20] * 32768, 13000);
    audio.setBuffer(0);
    assert.equal(audio.target, 4);
    for (let i = 15; i < 19; i++) audio.push(packet(i, i * 1000));
    const out = audio.render(13, .2);
    assert.ok(out.left.some(x => x > 0));
    assert.ok(audio.target > 4);
    assert.ok(audio.outgoing.length > 0);
});

test('LowBufferBridges240FramePacketsAnd128FrameRendersWithoutSilence', () => {
    for (const ms of [5, 10]) {
        const audio = processor('listen', ms);
        let next = 0, first = -1;
        // Deliver one 5 ms block every 240 frames, on the first render
        // callback whose starting sample is at or beyond its arrival time.
        for (let t = 0; t < 48000 * 3; t += 128) {
            if (t >= next * 240) audio.push(packet(next++, 12000));
            const {left, right} = audio.render(1);
            if (first < 0 && !left[10]) continue;
            if (first < 0) first = t;
            const offset = first === t ? 1 : 0;
            assert.ok(left.subarray(offset).every(x => x > .3), 'gap at ' + t);
            assert.ok(right.subarray(offset).every(x => x < -.3), 'gap at ' + t);
        }
        assert.ok(first >= 0 && first < ms * 48, 'unexpected pre-roll ' + first);
        assert.equal(audio.target, ms / 5);
    }
});

test('FirstTwoArrivalsCanBeReversedBeforeInitialPlayout', () => {
    const audio = processor('listen', 10);
    audio.push(packet(1, 16000));
    audio.push(packet(0, 8000));
    assert.ok(audio.render(3).left.every(x => x === 0));
    audio.push(packet(2, 16000));
    const samples = audio.render(3).left;
    assert.equal(samples[60] * 32768, 8000);
    assert.equal(samples[300] * 32768, 16000);
    audio.push(packet(0, 30000));
    assert.ok(audio.render(3).left.every(x => x <= 16000 / 32768));
});

test('AnIsolatedOpeningPairStillPlaysWithoutWaitingForAnotherSound', () => {
    const audio = processor('listen', 10);
    audio.push(packet(0, 12000));
    audio.push(packet(1, 12000));
    const sound = audio.render(12).left;
    const first = sound.findIndex(x => x > .3);
    assert.ok(first > 0 && first <= 960);
    assert.ok(sound.subarray(first, first + 470).every(x => x > .3));
});

test('StereoPlayoutReordersAndRejectsLateFrames', () => {
    const audio = processor('listen');
    for (const seq of [0,2,1]) audio.push(packet(seq, (seq + 1) * 4000));
    assert.ok(audio.render(1).left.every(x => x === 0));
    audio.push(packet(3,16000));
    const {left, right} = audio.render(7, 0.6);
    for (let i = 0; i < 4; i++) {
        assert.equal(left[100 + 240*i]*32768, (i+1)*4000);
        assert.equal(right[100 + 240*i]*32768, -(i+1)*4000);
    }
    audio.push(packet(0, 32000));
    assert.ok(audio.render(3).left.every(x => x < 0.51));
    assert.equal(audio.outgoing.length, 0);
});

test('LargeBacklogResumesAtLiveEdge', () => {
    const audio = processor('listen');
    audio.push(new ArrayBuffer(963));
    for (let i = 0; i < 20; i++) audio.push(packet(i, (i+1)*1000));
    assert.equal(audio.render(1).left[50]*32768, 17000);
    for (let i = 100; i < 104; i++) audio.push(packet(i, 2000));
    assert.equal(audio.render(1).right[50]*32768, -2000);
});

test('RepeatedLargeCaptureBatchesPlayContinuouslyAndTheFloorExpires', () => {
    const audio = processor('listen', 10);
    let id = 0;
    for (let batch = 0; batch < 20; batch++) {
        // A large hardware callback sends 80 ms together on a 5 ms stream.
        for (let i = 0; i < 16; i++) audio.push(packet(id++, 12000));
        const sound = audio.render(30).left;
        if (batch < 2) assert.equal(audio.playoutTarget, 2);
        if (batch > 3) {
            assert.equal(audio.playoutTarget, 17);
            assert.ok(sound.every(x => x > .3), 'interrupted batch ' + batch);
        }
    }
    let next = 0;
    for (let tick = 0; tick < 48000 * 3; tick += 128) {
        if (tick >= next) { audio.push(packet(id++, 12000)); next += 240; }
        audio.render(1);
    }
    assert.equal(audio.playoutTarget, 2);
});

test('LargeRenderCallbacksStayContinuousWhenTheSizeOfTheBatchFluctuates', () => {
    const audio = processor('listen', 10, 1536, 2048);
    let id = 0, heard = false;
    // One 2048-frame audio callback is sixteen consecutive 128-frame
    // renders. Only the boundary between callbacks delivers new packets.
    for (let b = 0; b < 120; b++) {
        const end = Math.floor((b+1)*2048/240) + (b % 21 === 2 ? 1 : 0);
        while (id < end) audio.push(packet(id++, 12000));
        const {left} = audio.render(16);
        if (b === 0) assert.ok(left.every(x => x === 0));
        else {
            assert.ok(left.subarray(heard ? 0 : 1).every(x => x > .3), 'interruption at ' + b);
            heard = true;
            assert.ok(audio.playoutTarget >= 9 && audio.playoutTarget <= 11);
        }
    }
    assert.equal(audio.target, 2);
});

test('AlternatingCallbackSizesKeepTheLargerFloorUntilTheInputBecomesRegular', () => {
    const audio = processor('listen', 10);
    let id = 0;
    // Stay just ahead of playback. Real capture callbacks can deliver two
    // or three 5 ms packets together, even on a lossless connection.
    for (const n of [3, 2, 3, 2, 2, 2]) {
        for (let i = 0; i < n; i++) audio.push(packet(id++, 12000));
        audio.render(3);
    }
    assert.equal(audio.playoutTarget, 4);
    audio.render(32);
    assert.equal(audio.playoutTarget, 5);
    audio.render(751);
    assert.equal(audio.playoutTarget, 2);
    assert.equal(audio.target, 2);
});

test('MicrophonePacketsPreserveFiveMillisecondFramingAcrossRenderQuanta', () => {
    const audio = processor('mic');
    audio.push(packet(0, 9000));
    const result = audio.render(15, 1.5);
    assert.ok(result.left.every(x => x === 0));
    assert.equal(audio.outgoing.length, 8);
    for (const [index, frame] of audio.outgoing.entries()) {
        assert.equal(frame.byteLength, 964);
        assert.equal(new DataView(frame).getUint32(0,true), index);
        assert.ok(new Int16Array(frame,4).every(x => x === 32767));
    }
});

test('WorkerWaitsForApprovalAndBoundsBackpressureOnBothTransports', () => {
    for (const rtc of [true, false]) for (const kbps of [10, 128, 450, 1536]) {
        const codec = kbps === 1536 ? null : module;
        const frames = kbps === 10 ? 960 : 240;
        let ws, now = 0;
        class WebSocket {
            constructor(url) { assert.equal(url,'wss://localhost:24833/listen'); ws = this; }
            readyState = 1;
            bufferedAmount = 0;
            sent = [];
            send(message) { this.sent.push(message); }
        }
        const self = {};
        runInNewContext(source('transport.js'), {
            self, location:{host:'localhost:24833'}, WebSocket, ArrayBuffer, RelayOpus,
            performance:{now:()=>now},
            importScripts(path) { assert.equal(path, '/opus.js'); },
            postMessage() {}, setInterval() { return 1; }
        });
        const port = { frames:[], postMessage(data) { this.frames.push(data); } };
        self.onmessage({data:{mode:'duplex',port,kbps,codec}});
        ws.onopen();
        port.onmessage({data:packet(0,1,frames)});
        assert.deepEqual(ws.sent, [codec ? 'duplex ' + kbps : 'duplex']);
        const channel = {readyState:'open',bufferedAmount:0,sent:[],send(data){this.sent.push(data);}};
        if (rtc) self.onmessage({data:{channel}});
        const link = rtc ? channel : ws;
        link.onmessage({data:packet(1,2)});
        assert.equal(port.frames.length,0);
        ws.onmessage({data:rtc ? 'start rtc' : 'start ws'});
        link.onmessage({data:new ArrayBuffer(codec ? 965 : 961)});
        assert.equal(port.frames.length,0);
        link.bufferedAmount = 964 * 6;
        port.onmessage({data:packet(10,1,frames)});
        link.bufferedAmount = 0;
        port.onmessage({data:packet(11,5000,frames)});
        assert.equal(link.sent.length, rtc ? 1 : 2);
        const wire = new Uint8Array(new Uint8Array(link.sent.at(-1))).buffer;
        assert.equal(new DataView(wire).getUint32(0,true),11);
        if (codec) assert.ok(wire.byteLength > 4 && wire.byteLength < 964);
        else assert.equal(wire.byteLength,964);
        link.onmessage({data:wire});
        assert.deepEqual(port.frames,[wire]);
        if (kbps === 128) {
            // A near-silent frame may be just a few bytes long even at 128 kbps.
            link.bufferedAmount = 160;
            for (let seq = 12; seq <= 20; seq++) port.onmessage({data:packet(seq,0)});
            assert.equal(new DataView(link.sent.at(-1)).getUint32(0,true),20);
        }
        // A 2048-frame callback can enqueue nine 5 ms frames before the
        // browser runs its transport task. Keep that batch intact.
        now += 50;
        link.bufferedAmount = 0;
        const before = link.sent.length;
        const batch = kbps === 10 ? 3 : 9;
        for (let i = 0; i < batch; i++) {
            port.onmessage({data:packet(i + 30, 13000 - i * 1300, frames)});
            assert.equal(link.sent.length, before + i + 1);
            link.bufferedAmount += link.sent.at(-1).byteLength;
        }
        now += 6;
        link.bufferedAmount = Math.max(964 * 6, link.bufferedAmount);
        port.onmessage({data:packet(41, 450, frames)});
        assert.equal(link.sent.length, before + batch, 'prior backlog must still block the next callback');
        link.bufferedAmount = 0;
        port.onmessage({data:packet(42, 450, frames)});
        assert.equal(link.sent.length, before + batch + 1);
    }
});
