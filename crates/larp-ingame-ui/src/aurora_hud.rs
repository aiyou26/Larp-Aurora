//! Automatic F9 layout. Use stack-backed text and the same bounds for toast avoidance.
use super::*;

pub(crate) const MARGIN: f32 = 18.0;
const HEADER: f32 = 34.0;
pub(super) const RELEASE_TAG: &str = concat!("V", env!("CARGO_PKG_VERSION_MAJOR"), ".", env!("CARGO_PKG_VERSION_MINOR"));
const MUTED: Rgba = Rgba::hex(0xB4C8DB);
const RULE: Rgba = Rgba::hex(0x40556B).with_alpha(126);
const LARGE: TypeToken = TypeToken {
    size: 29.0,
    line: 36.0,
    semibold: true,
};

pub(super) fn follows(settings: &Settings) -> bool {
    settings.get(SettingId::PerfCorner) == value::CORNER_F9
        && settings.get(SettingId::PerfOverlayStyle) == value::PERF_STYLE_MODERN
}

fn numbers(v: &View) -> (Line<32>, Line<32>, Line<32>) {
    let s = &v.stats;
    let (base, _) = v.status.measured_fps.unwrap_or((s.fps, s.fps));
    let fps = if s.samples == 0 || !s.fps.is_finite() {
        Line::format(format_args!("--"))
    } else {
        Line::format(format_args!("{:.0}", base))
    };
    let ms = if s.samples == 0 || !s.frame_ms.is_finite() {
        Line::format(format_args!("-- ms"))
    } else {
        Line::format(format_args!("{:.1} ms", 1000.0 / base.max(0.001)))
    };
    let base_low = v.status.base_low1_fps.unwrap_or_else(|| {
        if v.status.fg == FgHealth::Active { 0.0 } else { s.low1_fps }
    });
    let low = if s.samples == 0 || !base_low.is_finite() || base_low <= 0.0 {
        Line::format(format_args!("--"))
    } else {
        Line::format(format_args!("{:.0}", base_low))
    };
    (fps, ms, low)
}

fn memory(status: &PerfStatus) -> (Line<48>, Line<32>) {
    let (used, total, ram) = (
        status.vram_used_gb,
        status.vram_total_gb,
        status.ram_used_gb,
    );
    let vram = if used.is_finite() && used >= 0.0 && total.is_finite() && total > 0.0 {
        Line::format(format_args!("{used:.1}/{total:.1} GB"))
    } else {
        Line::new()
    };
    let ram = if ram.is_finite() && ram > 0.0 {
        Line::format(format_args!("{ram:.1} GB"))
    } else {
        Line::new()
    };
    (vram, ram)
}

fn mode(v: &View) -> Line<64> {
    let s = &v.status;
    let up = if s.upscaler.is_empty() {
        "Native"
    } else {
        s.upscaler
    };
    match s.fg {
        FgHealth::Active if s.fg_factor > 1 => {
            Line::format(format_args!("{up}  ·  FG {}×", s.fg_factor))
        }
        FgHealth::Paused => Line::format(format_args!("{up}  ·  FG Ⅱ")),
        FgHealth::Fallback => Line::format(format_args!("{up}  ·  FG 1×")),
        _ => Line::format(format_args!("{up}")),
    }
}

struct Strip {
    parts: [Line<64>; 7],
    count: usize,
    width: f32,
}
fn strip(p: &mut Painter, v: &View, limit: f32) -> Strip {
    let mut out = Strip {
        parts: [Line::new(); 7],
        count: 0,
        width: 34.0,
    };
    let (fps, ms, low) = numbers(v);
    let (vram, ram) = memory(&v.status);
    let labels = [
        p.localized("1% LOW"),
        p.localized("VRAM"),
        p.localized("RAM"),
    ];
    let mut add = |text: Line<64>| {
        let cost = if out.count == 0 {
            p.measure(text.as_str(), ty::LABEL, true)
        } else {
            p.measure(text.as_str(), ty::CAPTION, true) + 26.0
        };
        if out.width + cost <= limit || out.count == 0 {
            out.parts[out.count] = text;
            out.count += 1;
            out.width += cost;
        }
    };
    add(
        if let Some((base, out)) = base_and_output_fps(&v.stats, &v.status) {
            Line::format(format_args!("{base:.0} → {out:.0} FPS"))
        } else {
            Line::format(format_args!("{} FPS", fps.as_str()))
        },
    );
    if let Some((base, output)) = base_and_output_fps(&v.stats, &v.status) {
        add(Line::format(format_args!("{:.1} → {:.1} ms", 1000.0 / base.max(0.001), 1000.0 / output.max(0.001))));
    } else {
        add(Line::format(format_args!("{}", ms.as_str())));
    }
    add(Line::format(format_args!(
        "{}  {}",
        labels[0],
        low.as_str()
    )));
    add(mode(v));
    if !vram.as_str().is_empty() {
        add(Line::format(format_args!(
            "{}  {}",
            labels[1],
            vram.as_str()
        )))
    }
    if !ram.as_str().is_empty() {
        add(Line::format(format_args!(
            "{}  {}",
            labels[2],
            ram.as_str()
        )))
    }
    out
}

fn bounds(p: &mut Painter, v: &View) -> (Rect, Option<Strip>) {
    let available = (p.full_w() - v.sheet_visible_w(p.full_w())).max(2.0 * MARGIN + 1.0);
    let max = available - 2.0 * MARGIN;
    if v.hud_morph >= 0.5 {
        let bar = strip(p, v, max);
        let w = bar.width.min(max);
        (Rect::new((available - w) * 0.5, MARGIN, w, 38.0), Some(bar))
    } else {
        let (vram, ram) = memory(&v.status);
        let mem = !vram.as_str().is_empty() || !ram.as_str().is_empty();
        let specs = hud_specs_line(&v.status);
        let w = specs.map_or(304.0, |s| {
            (p.measure(s, ty::OVERLINE, false) + 32.0).clamp(304.0, 510.0)
        });
        let h = HEADER + 242.0 + if mem { 30.0 } else { 0.0 } + if specs.is_some() { 24.0 } else { 0.0 };
        (Rect::new(MARGIN, MARGIN, w.min(max), h), None)
    }
}
pub(super) fn footprint(p: &mut Painter, v: &View) -> Rect {
    bounds(p, v).0
}

fn trace(p: &mut Painter, v: &View, g: Rect) {
    let n = v.spark_n.min(SPARK_FRAMES);
    p.rect(Rect::new(g.x, g.y + g.h * 0.5, g.w, 1.0), RULE, 0.0);
    if n < 2 {
        return;
    }
    let samples = &v.spark[..n];
    let max = (v.stats.frame_ms * 1.85).max(16.67);
    let point = |i: usize| {
        [
            g.right() - ((n - 1 - i) as f32 * g.w / (SPARK_FRAMES - 1) as f32),
            g.bottom() - g.h * (samples[i] / max).clamp(0.0, 1.0),
        ]
    };
    // Bound the draw count even at high frame rates.
    let step = n.div_ceil(56);
    for i in (0..n - 1).step_by(step) {
        let j = (i + step).min(n - 1);
        let c = if samples[i..=j].iter().any(|&ms| ms > max) {
            vd::ACCENT_CORAL
        } else {
            AURORA[0].mix_srgb(AURORA[1], i as f32 / n as f32)
        };
        p.segment(point(i), point(j), 1.8, c);
    }
}

pub(super) fn paint(p: &mut Painter, v: &View) {
    let (r, bar) = bounds(p, v);
    let radius = if bar.is_some() { 19.0 } else { 14.0 };
    p.set_opacity(v.hud_vis);
    p.glass(r, INK.with_alpha(249), [radius; 4], 0.0);
    p.gradient(
        r,
        [
            Rgba::hex(0x0F343D).with_alpha(200),
            INK.with_alpha(160),
            Rgba::hex(0x1B1B3B).with_alpha(190),
        ],
        104.0,
        radius,
    );
    p.border(r, Rgba::hex(0x74A8B9).with_alpha(103), 1.0, radius, None);
    p.push_clip(r);
    if let Some(bar) = bar {
        let mut x = r.x + 17.0;
        for (i, part) in bar.parts[..bar.count].iter().enumerate() {
            if i > 0 {
                p.rect(Rect::new(x + 12.0, r.y + 12.0, 1.0, 14.0), RULE, 0.0);
                x += 26.0;
            }
            x += p.text(
                part.as_str(),
                x,
                r.y + 24.5,
                if i == 0 { ty::LABEL } else { ty::CAPTION },
                match i {
                    0 => AURORA[0],
                    3 => AURORA[1],
                    _ => vd::TEXT_PRIMARY,
                },
                true,
            );
        }
    } else {
        let (x, y, right) = (r.x + 16.0, r.y + HEADER, r.right() - 16.0);
        let badge_width = p.measure(RELEASE_TAG, ty::OVERLINE, false) + 18.0;
        let badge = Rect::new(right - badge_width, r.y + 8.0, badge_width, 20.0);
        p.rect(badge, AURORA[0].with_alpha(30), 10.0);
        p.text_center(RELEASE_TAG, badge.x + badge.w * 0.5, r.y + 22.5, ty::OVERLINE, AURORA[0]);
        if x + p.measure("Larp-Aurora", ty::LABEL, false) + 8.0 <= badge.x {
            p.text("Larp-Aurora", x, r.y + 24.0, ty::LABEL, vd::TEXT_PRIMARY, false);
        }
        p.rect(Rect::new(x, y, right - x, 1.0), RULE, 0.0);
        let (fps, ms, low) = numbers(v);
        let zh=p.is_localized();
        let pair=base_and_output_fps(&v.stats,&v.status);
        let base=pair.map(|(a,_)| Line::format(format_args!("{a:.0}"))).unwrap_or(fps);
        let output:Line<32>=pair.map(|(_,b)| Line::format(format_args!("{b:.0}")))
            .unwrap_or_else(||Line::format(format_args!("--")));
        let split=(x+right)*0.5;
        p.text(if zh {"基础 FPS"} else {"BASE FPS"},x,y+24.0,ty::OVERLINE,MUTED,false);
        p.text(if zh {"生成后 FPS"} else {"FG OUTPUT"},split+16.0,y+24.0,ty::OVERLINE,MUTED,false);
        p.text(base.as_str(),x,y+56.0,LARGE,AURORA[0],true);
        p.text(output.as_str(),split+16.0,y+56.0,LARGE,AURORA[1],true);
        p.rect(Rect::new(split,y+15.0,1.0,41.0),RULE,0.0);
        let title_ms: Line<32> = if let Some((a, _)) = pair {
            Line::format(format_args!("{:.1} ms", 1000.0 / a.max(0.001)))
        } else { ms };
        let output_ms: Line<32> = if let Some((_, b)) = pair {
            Line::format(format_args!("{:.1} ms", 1000.0 / b.max(0.001)))
        } else { Line::format(format_args!("-- ms")) };
        p.text(title_ms.as_str(),x,y+76.0,ty::CAPTION,MUTED,true);
        p.text(output_ms.as_str(),split+16.0,y+76.0,ty::CAPTION,MUTED,true);
        trace(p,v,Rect::new(x,y+87.0,right-x,22.0));
        let lo = p.localized("1% LOW");
        p.text(lo,x,y+132.0,ty::CAPTION,MUTED,false);
        p.text_right(low.as_str(),right,y+132.0,ty::CAPTION,WHITE,true);
        p.rect(Rect::new(x,y+143.0,right-x,1.0),RULE,0.0);
        let s=&v.status;
        let preset = if s.upscaler=="DLSS RR" && v.settings.get(SettingId::RrMode)!=0 {
            v.settings.label(SettingId::RrMode)
        } else { v.settings.label(SettingId::UpscaleQuality) };
        let sr:Line<64>=if s.upscaler.is_empty() {
            Line::format(format_args!("{}",p.localized("Native")))
        } else {
            Line::format(format_args!("{} · {}",s.upscaler,p.localized(preset)))
        };
        let fg:Line<64>=match s.fg {
            FgHealth::Active=>Line::format(format_args!("{}  {}×",s.fg_name,s.fg_factor)),
            FgHealth::Paused=>Line::format(format_args!("{}  Ⅱ",s.fg_name)),
            FgHealth::Fallback=>Line::format(format_args!("{}  1×",s.fg_name)),
            _=>Line::format(format_args!("{}",if zh {p.localized("关闭")} else {"Off"})),
        };
        use crate::telemetry::RrHealth;
        let (provider, label, tint) = match s.rr {
            RrHealth::Off => ("", if zh { "关闭" } else { "Off" }, MUTED),
            RrHealth::Warming => ("", if zh { "预热中" } else { "Warming up" }, AURORA[1]),
            RrHealth::OpenRr => ("OpenRR", if zh { "开启" } else { "On" }, AURORA[0]),
            RrHealth::Dlss => ("DLSS RR", if zh { "开启" } else { "On" }, AURORA[0]),
            RrHealth::Paused => ("", if zh { "已暂停" } else { "Paused" }, MUTED),
            RrHealth::Fallback => ("", if zh { "已回退" } else { "Fallback" }, vd::ACCENT_CORAL),
        };
        let state = if zh { p.localized(label) } else { label };
        let rr: Line<64> = if provider.is_empty() {
            Line::format(format_args!("{state}"))
        } else {
            Line::format(format_args!("{provider} · {state}"))
        };
        for (dy,title,info,tint) in [
            (167.0,if zh {"超分辨率"} else {"Upscaling"},sr,AURORA[0]),
            (193.0,if zh {"帧生成"} else {"Frame generation"},fg,AURORA[1]),
            (219.0, if zh { p.localized("光线重建") } else { "Ray reconstruction" }, rr, tint),
        ] {
            p.text(title,x,y+dy,ty::CAPTION,MUTED,false);
            let available=right-x-p.measure(title,ty::CAPTION,false)-10.0;
            let font=if p.measure(info.as_str(),ty::LABEL,false)>available {ty::OVERLINE} else {ty::LABEL};
            p.text_right(info.as_str(),right,y+dy,font,tint,false);
        }
        let (vram, ram) = memory(&v.status);
        let mut row = y + 234.0;
        if !vram.as_str().is_empty() || !ram.as_str().is_empty() {
            p.rect(Rect::new(x, row, right - x, 1.0), RULE, 0.0);
            if !vram.as_str().is_empty() {
                let w = p.text("VRAM", x, row + 22.0, ty::OVERLINE, MUTED, false);
                p.text(
                    vram.as_str(),
                    x + w + 6.0,
                    row + 22.0,
                    ty::OVERLINE,
                    WHITE,
                    true,
                );
            }
            if !ram.as_str().is_empty() {
                let a = p.text_right(ram.as_str(), right, row + 22.0, ty::OVERLINE, WHITE, true);
                p.text_right("RAM", a - 6.0, row + 22.0, ty::OVERLINE, MUTED, false);
            }
            row += 30.0;
        }
        if let Some(s) = hud_specs_line(&v.status) {
            p.text(s, x, row + 15.0, ty::OVERLINE, MUTED, false);
        }
    }
    p.pop_clip();
    p.set_opacity(1.0);
}
