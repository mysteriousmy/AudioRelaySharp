namespace Relay;

public static class StudioStyle
{
    public static readonly string Css = Colors() + Layout;

    // Build once. The frame clock interpolates computed colors when the class changes.
    static string Colors()
    {
        var css = new System.Text.StringBuilder();
        var white = new StudioTheme.Rgb(0xffffff);
        var night = new StudioTheme.Rgb(0x090d16);
        foreach (var theme in StudioTheme.All)
        {
            var bright = theme.Signal;
            var deep = theme.Accent(false);
            var active = theme.Active(true);
            var lightActive = theme.Active(false);
            css.AppendLine($$"""
                .app.hue-{{theme.Key}} {
                    --bg: {{theme.Background(true).Hex}};
                    --surface: {{new StudioTheme.Rgb(0x131722).Blend(bright, .027f).Hex}};
                    --raised: {{new StudioTheme.Rgb(0x1b202e).Blend(bright, .039f).Hex}};
                    --line: {{new StudioTheme.Rgb(0x232938).Blend(bright, .061f).Hex}};
                    --accent: {{bright.Hex}}; --active: {{active.Hex}}; --compare: {{theme.Echo.Hex}};
                    --on-accent: {{night.Blend(bright, .10f).Hex}}; --hover: {{bright.Blend(white,.26f).Hex}};
                    --thumb: {{bright.Blend(new(0x92a2b6), .52f).Hex}}b8;
                    --halo: {{bright.Hex}}30; --pressed: {{bright.Hex}}52;
                    --signal: {{bright.Hex}}; --badge: {{active.Hex}};
                    --hero: {{night.Blend(bright,.105f).Hex}}; --heroedge: {{night.Blend(bright,.32f).Hex}};
                    --hero-start: {{night.Blend(bright,.195f).Hex}}; --hero-end: {{theme.Edge.Hex}};
                    --hero-sub: {{new StudioTheme.Rgb(0xc1ccd9).Blend(bright,.16f).Hex}};
                    --hero-secondary: {{night.Blend(bright,.21f).Hex}};
                }
                .app.hue-{{theme.Key}}.light {
                    --bg: {{theme.Background(false).Hex}};
                    --surface: #ffffff; --raised: {{white.Blend(bright,.086f).Hex}};
                    --line: {{new StudioTheme.Rgb(0xdce3eb).Blend(deep,.043f).Hex}};
                    --accent: {{deep.Hex}}; --active: {{lightActive.Hex}}; --compare: {{theme.Companion(false).Hex}};
                    --on-accent: #ffffff; --hover: {{deep.Blend(night,.14f).Hex}}; --thumb: {{deep.Hex}}a6;
                    --halo: {{deep.Hex}}20; --pressed: {{deep.Hex}}38;
                }
                .tile-{{theme.Key}} {
                    --tile-ink: {{bright.Hex}}; --tile-bg: {{night.Blend(bright,.115f).Hex}};
                    --tile-on: {{active.Hex}}; --tile-edge: {{night.Blend(bright,.22f).Hex}};
                }
                .light .tile-{{theme.Key}} {
                    --tile-ink: {{deep.Hex}}; --tile-bg: {{white.Blend(bright,.102f).Hex}};
                    --tile-on: {{lightActive.Hex}}; --tile-edge: {{white.Blend(deep,.18f).Hex}};
                }
                """);
        }
        return css.ToString();
    }

    const string Layout = """
    .app {
        --ink: #f0f4fa; --muted: #a4b1c2; --danger: #ff908a;
        scrollbar-color: var(--thumb) transparent;
        width: 100%; height: 100%; background-color: var(--bg); color: var(--ink);
        font-family: var(--aw-font-family); font-size: 14px; display: flex; flex-direction: column;
    }
    .app.light {
        --ink: #172a37; --muted: #4d6174; --danger: #ac4141;
    }
    .row, .top, .brand, .btn, .nav, .navbtn, .iconbox, .split, .pill, .tabs, .radio, .pair, .brandbadge {
        display: flex; flex-direction: row; align-items: center; gap: 10px;
    }
    .col, .card, .stage, .body, .pane, .blank, .stack, .detail, .hero, .sheet { display: flex; flex-direction: column; }
    .stack { gap: 5px; min-width: 0; }
    .col { gap: 12px; min-width: 0; }
    .split { justify-content: space-between; }
    .grow { flex: 1; min-width: 0; }
    .wrap { flex-wrap: wrap; }
    .top { height: 74px; flex-shrink: 0; justify-content: space-between; padding: 0 36px;
        background-color: var(--surface); border-bottom: 1px solid var(--line); }
    .brand { gap: 11px; flex-shrink: 0; }
    .brandbadge { background-color: var(--badge); width: 39px; height: 39px; justify-content: center; border-radius: 12px; }
    .brandmark { width: 29px; height: 29px; }
    .wordmark { font-weight: 700; font-size: 19px; letter-spacing: -0.35px; }
    .extended .top { height: 68px; }
    .extended .top.with-controls { padding: 0 0 0 26px; }
    .resize { position: absolute; }
    .resize.north { top: 0; }
    .resize.south { bottom: 0; }
    .resize.west { left: 0; }
    .resize.east { right: 0; }
    .resize.horizontal { left: 11px; right: 11px; height: 5px; cursor: ns-resize; }
    .resize.vertical { top: 11px; bottom: 11px; width: 5px; cursor: ew-resize; }
    .resize.corner { width: 11px; height: 11px; cursor: nwse-resize; }
    .resize.north.east, .resize.south.west { cursor: nesw-resize; }
    .extended .overlay { top: 68px; }
    .extended .locked .top-actions, .extended .locked .nav { opacity: .5; }
    .window-tools, .caption-buttons, .caption-button, .caption-face {
        display: flex; flex-direction: row; align-items: center; flex-shrink: 0;
    }
    .window-tools, .caption-buttons { height: 100%; }
    .caption-divider { width: 1px; height: 22px; background-color: var(--line); margin: 0 10px 0 2px; }
    .caption-button { width: 40px; height: 100%; padding: 0; background-color: transparent;
        border: none; border-radius: 0; color: var(--muted); justify-content: center; cursor: default; }
    .caption-button.close { width: 50px; padding-right: 10px; }
    .caption-face { width: 36px; height: 34px; border-radius: 9px; justify-content: center;
        transition: background-color 130ms ease-out, color 130ms ease-out, transform 110ms ease-out; }
    .caption-button .icon { width: 17px; height: 17px; }
    .caption-button.maximize .icon { width: 15px; height: 15px; }
    .caption-button:hover .caption-face { background-color: var(--raised); color: var(--ink); }
    .caption-button:active .caption-face { background-color: var(--pressed); transform: scale(.92); }
    .caption-button.close:hover .caption-face { background-color: #d53648; color: #ffffff; }
    .caption-button.close:active .caption-face { background-color: #b52236; color: #ffffff; }
    @media (max-width: 1020px) {
        .extended .top-actions .pill { display: none; }
        .extended .top .navbtn { padding: 0 10px; }
    }
    .nav { gap: 6px; }
    .navbtn, .btn, .radio { color: var(--muted); justify-content: center; border-radius: 10px; cursor: pointer;
        height: 39px; padding: 0 16px; gap: 8px; font-size: 14px; font-weight: 500; flex-shrink: 0; }
    .navbtn, .radio { background-color: transparent; border: 1px solid transparent; }
    .navbtn:hover, .btn:hover, .radio:hover { background-color: var(--raised); color: var(--ink); }
    .navbtn.active, .radio.active { color: var(--accent); background-color: var(--active); }
    .btn { color: var(--ink); border: 1px solid var(--line); background-color: var(--raised); }
    .btn:hover { border-color: var(--muted); }
    .btn:active, .navbtn:active { opacity: 0.75; }
    .btn.main { background-color: var(--accent); color: var(--on-accent); border-color: var(--accent); font-weight: 650; }
    .btn.main:hover { background-color: var(--hover); }
    .btn.stop { border-color: #8a4247; color: #ffaca7; background-color: #3b2027; }
    .btn.ghost { background-color: transparent; border-color: transparent; color: var(--muted); }
    .btn.ghost:hover { background-color: var(--raised); color: var(--accent); }
    .btn.square { width: 38px; padding: 0; }
    .btn.small { height: 34px; font-size: 13px; padding: 0 12px; border-radius: 9px; }
    .btn.solid { color: var(--accent); background-color: var(--active); border-color: var(--active); }
    .icon { width: 18px; height: 18px; flex-shrink: 0; }
    .icon.big { width: 24px; height: 24px; }
    .iconbox { border-radius: 12px; width: 41px; height: 41px; color: var(--accent); background-color: var(--active);
        justify-content: center; flex-shrink: 0; }
    .quiet { color: var(--muted); font-size: 13px; }
    .tiny { font-size: 12px; color: var(--muted); }
    .bright { color: var(--accent); }
    .danger { color: var(--danger); }
    .strong { font-weight: 600; }
    .h1 { font-size: 26px; font-weight: 700; letter-spacing: -.3px; }
    .h2 { font-size: 17px; font-weight: 650; }
    .h3 { font-size: 15px; font-weight: 600; }
    .tag { font-weight: 600; letter-spacing: 1.6px; font-size: 11px; color: var(--accent); }
    .pill { background-color: var(--raised); color: var(--muted); padding: 6px 11px; gap: 7px; font-size: 12px; border-radius: 20px; }
    .pill.on { color: var(--accent); background-color: var(--active); }
    .dot { height: 7px; width: 7px; border-radius: 7px; background-color: var(--muted); }
    .on .dot { background-color: var(--accent); }
    .stage { flex: 1; width: 100%; min-height: 0; overflow-y: auto; overflow-x: hidden; align-items: center; }
    .body { width: 100%; max-width: 1200px; padding: 26px 36px 18px; gap: 20px; flex-shrink: 0; }
    /* Keep the scroll thumb clear of the 5px resize edges without shifting the cards. */
    .stage.inset-scroll { width: auto; margin: 0 5px; }
    .inset-scroll .body { max-width: 1190px; padding-left: 31px; padding-right: 31px; }
    .pane { gap: 18px; flex: 1; min-width: 0; }
    .columns { display: flex; flex-direction: row; align-items: stretch; gap: 20px; }
    .card { background-color: var(--surface); padding: 20px 23px; border: 1px solid var(--line); border-radius: 18px; gap: 16px; }
    .fill { flex-grow: 1; }
    .hero { overflow: hidden; border-radius: 20px; background-color: var(--hero);
        background-image: linear-gradient(108deg, var(--hero-start) 0%, var(--hero) 50%, var(--hero-end) 100%);
        border: 1px solid var(--heroedge); padding: 25px 28px; gap: 12px; color: #f3fffc; position: relative; }
    .hero .tag { color: var(--signal); }
    .hero .quiet { color: var(--hero-sub); }
    .hero .h1 { color: #f7faff; }
    .hero .heroaction { margin-top: 5px; }
    .hero .btn.main { color: #0a1420; background-color: var(--signal); border-color: var(--signal); }
    .hero .btn.main:hover { opacity: .86; }
    .hero .secondary { background-color: var(--hero-secondary); color: #ecf3ff; border-color: var(--heroedge); }
    .hero .secondary:hover { border-color: var(--signal); }
    .wave { width: 100%; height: 142px; }
    .visual { width: 49%; }
    .comparison { color: var(--compare); }
    .rule { height: 1px; background-color: var(--line); flex-shrink: 0; }
    .blank { padding: 12px 4px; gap: 9px; align-items: center; justify-content: center; flex-grow: 1; }
    .radar { width: 82px; height: 72px; }
    .blank .quiet { text-align: center; }
    .app .entry { height: 40px; flex: 1; min-width: 0; background-color: var(--bg); color: var(--ink);
        border: 1px solid var(--line); border-radius: 10px; }
    .app .entry:hover { background-color: var(--bg); border-color: var(--muted); }
    .field { width: 100%; min-width: 0; }
    .meter { height: 5px; width: 100%; }
    .chart { height: 94px; width: 100%; }
    .readout { font-size: 20px; font-weight: 600; }
    .runtime { border-top: 1px solid var(--line); padding: 12px 0 0; }
    .desktophero { padding: 19px 26px; }
    .desktophero .col { gap: 9px; }
    .console .card { gap: 10px; padding: 16px 22px; }
    .columns .card { flex: 1; min-width: 0; }
    .tabs { gap: 5px; padding: 4px; background-color: var(--bg); border-radius: 12px; }
    .languages { width: 190px; }
    .languages .tabs { background-color: var(--surface); }
    .mobile .languages { width: 170px; }
    .preferences .card { gap: 12px; }
    .preferences .toggle { padding: 3px 0; }
    .card.updates { gap: 12px; padding: 16px 22px; }
    .updates.highlight { background-color: var(--active); border-color: var(--accent); }
    .updates.split-update { flex-direction: row; align-items: center; }
    .radio { flex: 1; padding: 0 9px; height: 34px; font-size: 13px; }
    .detail { border-radius: 12px; padding: 16px; gap: 12px; background-color: var(--raised); }
    .notice { border-radius: 12px; padding: 10px 14px; background-color: var(--raised); }
    .overlay { position: absolute; inset: 0; background-color: #030811bb; display: flex; align-items: center;
        justify-content: center; padding: 16px; }
    .sheet { width: 100%; max-width: 440px; max-height: 94%; overflow-x: hidden; overflow-y: auto; padding: 24px; gap: 16px;
        border-radius: 20px; background-color: var(--surface); border: 1px solid var(--line); }
    .code { font-size: 36px; font-weight: 700; letter-spacing: 7px; color: var(--accent); }
    .qr { width: 194px; height: 194px; align-self: center; }
    .sheet > * { flex-shrink: 0; }
    .sheet.dialog { overflow: hidden; }
    .sheet .sheetbody { display: flex; flex-direction: column; flex-shrink: 1; min-height: 0;
        overflow-y: auto; overflow-x: hidden; gap: 16px; margin: 0 -14px; padding: 0 14px; }
    .sheetbody > * { flex-shrink: 0; }
    .sheet .quiet { line-height: 1.48; }
    .selectfield, .choice, .toggle, .choices, .track, .checkring {
        display: flex; flex-direction: row; align-items: center; flex-shrink: 0;
    }
    .selectfield, .choice, .toggle {
        width: 100%; gap: 10px; color: var(--ink); font-size: 14px; text-align: left; white-space: normal;
        border-radius: 11px; cursor: pointer; justify-content: flex-start;
    }
    .selectfield, .choice { padding: 10px 13px; border: 1px solid var(--line); background-color: var(--raised); }
    .selectfield { min-height: 44px; }
    .selectfield .icon { color: var(--muted); width: 16px; height: 16px; }
    .selectfield .selection, .choice .selection { flex-shrink: 0; white-space: nowrap; }
    .selection { color: var(--accent); font-weight: 600; font-size: 13px; }
    .chevron { width: 8px; height: 8px; border-top: 1.6px solid var(--muted); border-right: 1.6px solid var(--muted);
        transform: rotate(45deg); margin: 0 3px 0 1px; }
    .selectfield:hover, .choice:hover { border-color: var(--accent); }
    .selectfield:hover .chevron { transform: translateX(2px) rotate(45deg); border-color: var(--accent); }
    .choices { flex-direction: column; align-items: stretch; gap: 8px; }
    .choice { gap: 12px; padding: 13px 14px; }
    .choice .stack { gap: 3px; }
    .choice .quiet { line-height: 1.4; }
    .choice.compact { min-height: 44px; padding: 10px 12px; }
    .quality { gap: 6px; }
    .rate { width: 75px; flex-shrink: 0; }
    .checkring { width: 18px; height: 18px; border-radius: 12px; border: 1.6px solid var(--muted); justify-content: center; }
    .checkcore { width: 10px; height: 10px; border-radius: 6px; background-color: var(--accent); opacity: 0; transform: scale(.45); }
    .choice.chosen { border-color: var(--accent); color: var(--accent); background-color: var(--active); }
    .chosen .checkring, .choice:hover .checkring { border-color: var(--accent); }
    .android .choice:not(.chosen):hover { border-color: var(--line); }
    .android .choice:not(.chosen):hover .checkring { border-color: var(--muted); }
    .chosen .checkcore { opacity: 1; transform: scale(1); }
    .selectedtick { width: 7px; height: 13px; border-bottom: 2px solid var(--accent); border-right: 2px solid var(--accent);
        margin-right: 4px; transform: rotate(45deg); }
    .toggle { padding: 5px 0; gap: 16px; background-color: transparent; border: 0; }
    .toggle:hover .h3 { color: var(--accent); }
    .track { width: 44px; height: 25px; padding: 3px; background-color: var(--raised); border: 1px solid var(--line); border-radius: 16px; }
    .knob { width: 17px; height: 17px; border-radius: 12px; background-color: var(--muted); }
    .toggle:hover .track { border-color: var(--muted); }
    .checked .track { background-color: var(--accent); border-color: var(--accent); }
    .checked .knob { transform: translateX(19px); background-color: var(--surface); }
    .toggle.short { width: auto; gap: 11px; padding: 0; min-height: 32px; }
    .palette-row, .swatch, .swatch-label, .swatch-badge, .palette-icon {
        display: flex; flex-direction: row; align-items: center; gap: 12px;
    }
    .palettes { display: flex; flex-direction: column; gap: 12px; }
    .swatch { flex: 1; min-width: 0; }
    .swatch {
        height: 86px; flex-direction: column; align-items: stretch; justify-content: space-between;
        padding: 11px 0 0; gap: 3px; border-radius: 13px; overflow: hidden; font-size: 14px;
        background-color: var(--tile-bg); border: 1.5px solid var(--tile-edge); color: var(--tile-ink); cursor: pointer;
    }
    .swatch-label { justify-content: space-between; padding: 0 12px; gap: 3px; }
    .swatch-badge { width: 17px; height: 17px; border-radius: 9px; background-color: var(--tile-ink);
        justify-content: center; transform: scale(.6); opacity: 0; }
    .swatch-tick { width: 5px; height: 9px; margin-bottom: 2px; transform: rotate(45deg);
        border-right: 1.8px solid var(--tile-bg); border-bottom: 1.8px solid var(--tile-bg); }
    .swatch:hover { border-color: var(--tile-ink); transform: translateY(-2px); }
    .android .swatch:not(.selected):hover { border-color: var(--tile-edge); transform: none; }
    .swatch.selected { background-color: var(--tile-on); border-color: var(--tile-ink); }
    .swatch.selected .swatch-badge { opacity: 1; transform: scale(1); }
    .swatch-art { width: 100%; height: 47px; }
    .palette-icon { width: 22px; height: 22px; gap: 3px; justify-content: center; }
    .chip { height: 12px; width: 4px; border-radius: 3px; background-color: var(--accent); }
    .chip.center { height: 20px; background-color: var(--compare); }
    .chip.last { height: 15px; }
    .app .web-tools { gap: 7px; }
    .app .web-tools .btn { padding: 0 9px; height: 34px; }
    .mobile .palettes, .mobile .palette-row { gap: 9px; }
    .mobile .swatch { height: 77px; padding-top: 10px; font-size: 13px; }
    .mobile .swatch-label { padding: 0 9px; }
    .mobile .swatch-art { height: 40px; }
    .mobile .gallery { gap: 10px; }
    .mobile .sheet.appearance-wide { max-width: 748px; }
    .mobile .card.appearance.low { padding: 11px 16px; }
    .dim, .selectfield.unavailable { opacity: .51; cursor: default; }
    .selectfield.unavailable { border-color: var(--line); background-color: var(--bg); }
    .selectfield.unavailable .selection { color: var(--muted); }
    .btn:disabled { opacity: .52; cursor: default; }
    .app .aw-slider [part="range"] { background-color: var(--accent); }
    .app .aw-slider [part="thumb"] { border-color: var(--accent); }
    .app .aw-slider:hover [part="thumb"] { box-shadow: 0 0 0 5px var(--halo); }
    .app .aw-slider:active [part="thumb"] { box-shadow: 0 0 0 7px var(--pressed); }
    .app .aw-slider:disabled { opacity: .52; }
    .app .entry:focus-within { border-color: var(--accent); }
    .selectfield:focus-visible, .choice:focus-visible, .navbtn:focus-visible, .btn:focus-visible,
    .toggle:focus-visible, .radio:focus-visible, .swatch:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
    @keyframes appear { from { opacity: 0; } to { opacity: 1; } }
    @keyframes rise { from { opacity: 0; transform: translateY(10px); } to { opacity: 1; transform: translateY(0); } }
    @keyframes panel {
        from { opacity: 0; transform: translateY(15px) scale(.975); }
        to { opacity: 1; transform: translateY(0) scale(1); }
    }
    @keyframes enter { from { opacity: .1; transform: translateX(10px); } to { opacity: 1; transform: translateX(0); } }
    @keyframes select {
        0% { transform: scale(.6); opacity: .3; }
        72% { transform: scale(1.12); opacity: 1; }
        100% { transform: scale(1); }
    }
    @keyframes scan { from { transform: rotate(0); } to { transform: rotate(360deg); } }
    .body { animation: rise 195ms ease-out; }
    .overlay { animation: appear 135ms ease-out; }
    .sheet { animation: panel 190ms cubic-bezier(.2,.8,.25,1); }
    .notice, .session, .peer { animation: enter 210ms ease-out; }
    .chosen .checkcore, .navbtn.active .icon, .swatch.selected .swatch-badge { animation: select 230ms ease-out; }
    .refreshing { color: var(--accent); }
    .refreshing .icon { animation: scan 830ms ease-in-out; }
    .navbtn, .radio, .btn, .choice, .selectfield, .track, .knob, .chevron, .checkring, .entry, .iconbox, .swatch, .swatch-badge,
    .app .aw-slider [part="thumb"] {
        transition: background-color 160ms ease-out, color 145ms ease-out, border-color 150ms ease-out,
            transform 160ms cubic-bezier(.2,.8,.25,1), opacity 120ms ease-out, box-shadow 150ms ease-out;
    }
    .knob { transition: transform 200ms cubic-bezier(.2,.85,.3,1.15), background-color 165ms ease-out; }
    .btn:hover { transform: translateY(-1px); }
    .btn:active, .navbtn:active, .radio:active, .choice:active, .selectfield:active, .toggle:active .track, .swatch:active {
        transform: scale(.964); transition-duration: 60ms;
    }
    .app, .app .card, .app .top, .app .nav, .pill, .brandbadge, .hero, .sheet, .tabs, .detail,
    .notice, .rule, .dot, .chip, .selection, .quiet, .tiny, .bright, .comparison, .tag, .code, .aw-slider [part="range"] {
        transition: background-color 300ms ease-out, border-color 270ms ease-out, color 240ms ease-out;
    }
    .app.still, .app.still * { animation: none !important; transition: none !important; }
    @media (prefers-reduced-motion: reduce) {
        .app, .app * { animation: none !important; transition: none !important; }
    }
    .mobile .top { height: 60px; padding: 0 16px; }
    .mobile.extended .overlay { top: 60px; }
    .mobile .top.with-controls { padding: 0 0 0 14px; gap: 6px; }
    .mobile .with-controls .wordmark { font-size: 15px; }
    .mobile .with-controls .square { width: 32px; height: 34px; }
    .mobile .caption-divider { margin: 0 5px 0 2px; }
    .mobile .caption-button { width: 34px; }
    .mobile .caption-button.close { width: 40px; padding-right: 6px; }
    .mobile .caption-face { width: 32px; height: 32px; }
    .mobile .body { padding: 16px 14px 38px; gap: 14px; }
    .mobile .inset-scroll .body { padding-left: 9px; padding-right: 9px; }
    .mobile .card { padding: 17px 16px; gap: 14px; border-radius: 16px; }
    .mobile .hero { padding: 19px 18px; gap: 10px; }
    .mobile .wordmark { font-size: 17px; }
    .mobile .h1 { font-size: 22px; }
    .mobile .btn { padding: 0 12px; }
    .mobile .square { padding: 0; }
    .mobile .nav { background-color: var(--surface); border-top: 1px solid var(--line); padding: 9px 10px 12px;
        justify-content: space-between; flex-shrink: 0; }
    .mobile .navbtn { flex: 1; padding: 0 7px; height: 42px; font-size: 13px; gap: 5px; }
    .mobile .visual { width: 100%; }
    .mobile .wave { height: 76px; }
    .mobile .brand { gap: 7px; }
    .mobile .top .row { gap: 4px; }
    .mobile .iconbox { width: 34px; height: 34px; }
    .mobile .brandbadge { width: 34px; height: 34px; }
    .mobile .radio { padding: 0 5px; }
    .mobile .sheet { padding: 18px; gap: 13px; }
    .mobile .sheetbody { gap: 13px; }
    .mobile .overlay { padding: 12px; }
    .mobile .selectfield { gap: 8px; padding: 10px; }
    .mobile .choice { gap: 10px; padding: 11px; }
    .mobile .compact { gap: 8px; padding: 9px 10px; }
    .mobile .rate { width: 67px; font-size: 13px; }
    .mobile .quality .quiet { font-size: 12px; }
    .mobile .selectedtick { display: none; }
    .android { padding: 31px 0 32px; }
    """;
}
