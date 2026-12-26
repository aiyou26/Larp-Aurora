#![cfg(windows)]
use larp_ingame_ui::{OverlayShell, chinese, showcase};
use larp_ingame_ui::settings::{SettingId, Settings, value};
use larp_ui::{
    primitives::{FramePacket, OutputSpec},
    text::{TextSystem, Weight},
};

#[test]
fn classic_uses_native_dpad_without_a_picker() {
    let mut text = TextSystem::new();
    if text.has_glyph(Weight::Regular, '角') { text.translate = Some(chinese::translate); }
    let boot = Settings::defaults().with(SettingId::PerfHud, value::HUD_OFF).with(SettingId::BootHint, value::OFF);
    let mut shell = OverlayShell::new(boot, showcase::display_4k(), 0.0);
    let mut host = showcase::RecordingHost::default();
    shell.tick(3.0, &mut host);
    let idle = shell.is_idle();
    let mut packet = FramePacket::with_capacity();
    shell.build(&mut packet, &mut text, OutputSpec::new(2276,1280,1),1).unwrap();
    assert!(packet.quads().is_empty());
    assert_eq!(shell.is_idle(),idle);
}
