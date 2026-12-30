"""Stable public URLs. Wiki page names deliberately stay independent of display titles."""
from typing import NamedTuple


class Chapter(NamedTuple):
    slug: str
    wiki: tuple[str, str] | None
    menu: tuple[str, str]
    title: tuple[str, str]


GROUPS = {
    'index': ('User guide', '使用指南'),
    'install': ('Getting connected', '开始连接'),
    'phone-mic': ('Listen and talk', '收听与通话'),
    'android-audio': ('Audio routing', '音频路由'),
    'quality': ('Controls and help', '设置与排查'),
}

CHAPTERS = [
    Chapter('index', ('Home', '中文使用教程'),
            ('Handbook', '使用手册'), ('AudioRelaySharp handbook', 'AudioRelaySharp 图文使用手册')),
    Chapter('quick-start', None,
            ('First connection', '第一次连接'), ('Connect your phone and computer', '第一次连接手机和电脑')),
    Chapter('install', ('Install-and-update', '安装与更新'),
            ('Install and update', '安装与更新'), ('Install and update AudioRelaySharp', '安装与更新 AudioRelaySharp')),
    Chapter('network', ('Wi-Fi-and-USB-tethering', '局域网与USB连接'),
            ('Wi-Fi and USB', '局域网与 USB'), ('Connect over Wi-Fi, Ethernet or USB', '通过局域网或 USB 连接')),
    Chapter('web', ('Web-player-and-pairing', '浏览器连接与配对'),
            ('Browser pairing', '浏览器连接与配对'), ('Open and pair the web player', '打开网页播放器并完成配对')),
    Chapter('phone-mic', ('Use-an-Android-phone-as-a-PC-microphone', '手机当电脑麦克风-Android'),
            ('Phone mic · Android', '手机麦克风 · App'), ('Use an Android phone as a PC microphone', '手机当电脑麦克风 · Android App')),
    Chapter('browser-mic', ('Use-a-phone-as-a-microphone-without-an-app', '手机当电脑麦克风-免安装'),
            ('Phone mic · Browser', '手机麦克风 · 网页'), ('Use your phone as a microphone without an app', '手机当电脑麦克风 · 免装 App')),
    Chapter('listen', ('Listen-to-computer-audio-on-a-phone', '用手机听电脑声音'),
            ('Listen on a phone', '用手机听电脑声音'), ('Listen to computer audio on a phone', '用手机听电脑声音')),
    Chapter('headset', ('Two-way-audio-without-echo', '双向传输与消除耳返'),
            ('Two-way audio and echo', '双向传输与消除耳返'), ('Use a headset without hearing yourself', '双向传输时如何消除耳返')),
    Chapter('meetings', ('Microphone-setup-for-meetings-and-OBS', '会议与录音软件的麦克风设置'),
            ('Meetings and OBS', '会议与录音软件'), ('Choose the right microphone in calls and OBS', '在会议软件和 OBS 中选择麦克风')),
    Chapter('voice', ('Mic-test-and-noise-removal', '麦克风试音与降噪'),
            ('Mic test and noise removal', '试音、降噪与闭麦'), ('Test your mic, remove noise and mute', '麦克风试音、AI 降噪与闭麦')),
    Chapter('android-audio', ('Share-Android-app-audio', '分享安卓应用声音'),
            ('Android app audio', '分享安卓应用声音'), ('Stream Android app audio to a computer', '把安卓应用声音传给电脑')),
    Chapter('computers', ('Stream-between-computers', '两台电脑互传音频'),
            ('Computer to computer', '电脑之间互传声音'), ('Share audio between two computers', '两台电脑互传音频')),
    Chapter('routing', ('Route-apps-to-different-devices', '分应用与多设备路由'),
            ('Per-app routing', '分应用与多设备路由'), ('Send different apps to different devices', '让不同设备收听不同的应用')),
    Chapter('quality', ('Audio-quality-and-latency', '音质与延迟'),
            ('Sound quality and delay', '音质与延迟'), ('Tune sound quality, latency and buffering', '调整音质、延迟与播放缓冲')),
    Chapter('settings', ('Connections-and-settings', '连接管理与设置'),
            ('Connections and settings', '连接管理与设置'), ('Manage connections and preferences', '管理连接和设备偏好')),
    Chapter('terminal', None,
            ('CLI and TUI', '命令行与终端'), ('Run the audio service from a terminal', '用命令行和终端面板控制音频服务')),
    Chapter('troubleshooting', ('Troubleshooting', '常见问题排查'),
            ('Troubleshooting', '常见问题排查'), ('Troubleshoot connections and audio', '常见连接与声音问题排查')),
]
