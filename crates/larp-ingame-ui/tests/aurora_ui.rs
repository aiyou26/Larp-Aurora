#![cfg(windows)]
use larp_ingame_ui::OverlayShell;
use larp_ingame_ui::input::{InputEvent, InputKind, Key};
use larp_ingame_ui::settings::{SettingId, Settings, value};
use larp_ui::primitives::FramePacket;

#[test]
fn basic_f10_reaches_the_ps5_pro_preset_with_the_keyboard() {
    let boot = Settings::defaults()
        .with(SettingId::GraphicsPreset, 1)
        .with(SettingId::Upscaler, 1)
        .with(SettingId::UpscaleQuality, 1)
        .with(SettingId::FrameGen, value::FG_2X)
        .with(SettingId::Reflex, value::OFF)
        .with(SettingId::StreamlineFg, 4)
        .with(SettingId::RayReconstruction, value::OFF)
        .with(SettingId::PerfHud, value::HUD_OFF)
        .with(SettingId::BootHint, value::OFF);
    let mut shell = OverlayShell::new(boot, showcase::display_4k(), 0.0);
    let mut host = showcase::RecordingHost::default();
    let mut t = 1.0;
    shell.tick(t, &mut host);
    for i in 0..64 {
        if shell.focused() == Some(SettingId::GraphicsPreset) {
            break;
        }
        let key = if i == 0 { Key::F10 } else { Key::Down };
        for down in [true, false] {
            shell.handle(
                InputEvent {
                    t,
                    kind: InputKind::Key { key, down },
                },
                &mut host,
            );
            t += 0.08;
            shell.tick(t, &mut host);
        }
    }
    assert_eq!(shell.focused(), Some(SettingId::GraphicsPreset));
    assert_eq!(shell.settings().label(SettingId::GraphicsPreset), "PS5 Pro");
    for _ in 0..90 {
        t += 1.0 / 60.0;
        shell.tick(t, &mut host);
    }
    let mut text = TextSystem::new();
    if !text.has_glyph(Weight::Regular, '图') {
        return;
    }
    text.translate = Some(chinese::translate);
    let mut packet = FramePacket::with_capacity();
    let (width, height) = (1920, 1080);
    shell
        .build(&mut packet, &mut text, OutputSpec::new(width, height, 1), 1)
        .unwrap();
    assert!(!text.overflowed());
    if let Some(dir) = std::env::var_os("AURORA_SHOTS").map(std::path::PathBuf::from) {
        std::fs::create_dir_all(&dir).unwrap();
        let bg = Image {
            width,
            height,
            rgba: [23, 38, 59, 255].repeat((width * height) as usize),
        };
        let image = render(
            &packet,
            &bg,
            text.atlas().pixels(),
            ATLAS_SIZE,
            UiParams::default(),
        );
        larp_ui::soft::write_png(&image, &dir.join("ps5pro.png")).unwrap();
    }
}
use larp_ingame_ui::{chinese, showcase};
use larp_ui::{
    primitives::OutputSpec,
    raster::{Image, render},
    shade::UiParams,
    text::{ATLAS_SIZE, TextSystem, Weight},
};

#[test]
fn chinese_frames_use_cached_system_glyphs() {
    let mut text = TextSystem::new();
    if !text.has_glyph(Weight::Regular, '简') {
        return;
    }
    text.translate = Some(chinese::translate);
    for c in "简体中文极光图形设置帧生成".chars() {
        let glyph = text.glyph(Weight::Regular, 18.0, c);
        assert!(glyph.uv[2] > glyph.uv[0] && glyph.advance > 0.0);
        assert_ne!(glyph.uv, text.atlas().replacement_uv());
    }
    let (width, height) = (1920, 1080);
    let spec = OutputSpec::new(width, height, 1);
    let frames = showcase::frames(spec, &mut text).unwrap();
    assert!(!text.overflowed());
    if let Some(dir) = std::env::var_os("AURORA_SHOTS").map(std::path::PathBuf::from) {
        std::fs::create_dir_all(&dir).unwrap();
        let bg = Image {
            width,
            height,
            rgba: [26, 40, 60, 255].repeat((width * height) as usize),
        };
        for (i, (_, frame)) in frames.iter().enumerate() {
            let img = render(
                frame,
                &bg,
                text.atlas().pixels(),
                ATLAS_SIZE,
                UiParams::default(),
            );
            larp_ui::soft::write_png(&img, &dir.join(format!("ui{i}.png"))).unwrap();
        }
    }
}

#[test]
fn f9_left_then_center_then_off() {
    verify_hud(false);
}

#[test]
fn traditional_chinese_hud() {
    verify_hud(true);
}

fn verify_hud(traditional: bool) {
    use larp_ui::primitives::SLOT_CORNER;
    let mut text = TextSystem::new();
    if traditional {
        if !text.has_glyph(Weight::Regular, '體') { return; }
        text.translate = Some(chinese::traditional);
        for c in "基礎生成後影格記憶體畫質".chars() {
            assert!(text.has_glyph(Weight::Regular, c));
        }
    } else if text.has_glyph(Weight::Regular, '显') {
        text.translate = Some(chinese::translate);
    }
    let mut shell = OverlayShell::new(
        Settings::defaults().with(SettingId::BootHint, value::OFF).with(SettingId::UpscaleQuality,2),
        showcase::display_4k(),
        0.0,
    );
    let mut host = showcase::RecordingHost::default();
    let mut status = showcase::perf_status();
    status.upscaler = "FSR 4";
    status.fg_name = "XeSS";
    status.fg_factor=2;
    status.measured_fps=Some((41.2,82.3));
    status.vram_total_gb = 16.0;
    shell.set_perf_status(status);
    let mut t = 0.0;
    for sample in showcase::gameplay_samples() {
        shell.push_frame_sample(sample);
        t += 0.016;
        shell.tick(t, &mut host);
    }
    for i in 0..4 {
        if i > 0 {
            for down in [true, false] {
                shell.handle(
                    InputEvent {
                        t,
                        kind: InputKind::Key { key: Key::F9, down },
                    },
                    &mut host,
                );
                t += 0.05;
                shell.tick(t, &mut host);
            }
        }
        for _ in 0..90 {
            t += 0.016;
            shell.tick(t, &mut host);
        }
        for (w, h) in [(1280, 720), (1920, 1080), (3440, 1440), (3840, 2160)] {
            let mut packet = FramePacket::with_capacity();
            shell
                .build(&mut packet, &mut text, OutputSpec::new(w, h, 1), 1 + i)
                .unwrap();
            let panel = packet.glass().iter().find(|g| g.slot == SLOT_CORNER);
            if i == 2 {
                assert!(panel.is_none());
                continue;
            }
            let [l, y, r, b] = panel.expect("F9 shows panel").rect;
            assert!(y >= 0 && l >= 0 && r <= w as i32);
            if i == 1 {
                assert!((l + r - w as i32).abs() <= 2);
                assert!(b - y <= h as i32 / 20);
            } else {
                assert!(l < w as i32 / 20 && b - y > h as i32 / 12);
            }
            if i < 2
                && w == 1920
                && let Some(dir) = std::env::var_os("AURORA_SHOTS").map(std::path::PathBuf::from)
            {
                std::fs::create_dir_all(&dir).unwrap();
                let bg = Image {
                    width: w,
                    height: h,
                    rgba: [36, 55, 75, 255].repeat((w * h) as usize),
                };
                let img = render(
                    &packet,
                    &bg,
                    text.atlas().pixels(),
                    ATLAS_SIZE,
                    UiParams::default(),
                );
                let (width, height) = ((r - l + 32) as u32, (b - y + 32) as u32);
                let mut rgba = Vec::new();
                for row in y - 16..b + 16 {
                    let start = (row * w as i32 + l - 16) as usize * 4;
                    rgba.extend_from_slice(&img.rgba[start..start + 4 * width as usize]);
                }
                larp_ui::soft::write_png(
                    &Image {
                        width,
                        height,
                        rgba,
                    },
                    &dir.join(format!("{}f9-{i}.png", if traditional { "hant-" } else { "" })),
                )
                .unwrap();
            }
        }
    }
}

#[test]
fn wheel_hints_stay_centered_without_f9_and_clear_on_release() {
    use larp_ingame_ui::paint::PageHint;
    use larp_ui::primitives::SLOT_TOP;
    let mut text = TextSystem::new();
    let mut shell = OverlayShell::new(
        Settings::defaults().with(SettingId::BootHint, value::OFF).with(SettingId::PerfHud, value::HUD_OFF),
        showcase::display_4k(), 0.0,
    );
    for lang in ["en", "zh-CN", "zh-TW"] {
        text.translate = match lang {
            "zh-CN" if text.has_glyph(Weight::Regular, '滚') => Some(chinese::translate),
            "zh-TW" if text.has_glyph(Weight::Regular, '滾') => Some(chinese::traditional),
            _ => None,
        };
        for mode in [PageHint::Weapons, PageHint::Vehicle, PageHint::Off] {
            shell.set_page_hint(mode);
            for (w, h) in [(1280,720), (1920,1080), (3440,1440), (3840,2160)] {
                let mut packet = FramePacket::with_capacity();
                shell.build(&mut packet, &mut text, OutputSpec::new(w, h, 1), 1).unwrap();
                let region = packet.glass().iter().find(|g| g.slot == SLOT_TOP);
                if mode == PageHint::Off {
                    assert!(region.is_none());
                    continue;
                }
                let [left, top, right, bottom] = region.unwrap().rect;
                assert!((left + right - w as i32).abs() <= 2);
                assert!(left > 0 && right < w as i32 && top > h as i32 * 4 / 5 && bottom < h as i32);
                if w == 1280 && let Some(path) = std::env::var_os("AURORA_SHOTS").map(std::path::PathBuf::from) {
                    std::fs::create_dir_all(&path).unwrap();
                    let bg = Image { width: w, height: h, rgba: [36,55,75,255].repeat((w*h) as usize) };
                    let img = render(&packet, &bg, text.atlas().pixels(), ATLAS_SIZE, UiParams::default());
                    larp_ui::soft::write_png(&img, &path.join(format!("hint-{mode:?}-{lang}.png"))).unwrap();
                }
            }
        }
    }
}
