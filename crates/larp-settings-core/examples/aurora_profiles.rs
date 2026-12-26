//! Generate the WPF launcher's embedded profile data from the F10 templates.
use larp_settings_core::presets::AURORA_PRESETS;
use std::fmt::Write;
fn main() {
    let mut text=String::new();
    for profile in AURORA_PRESETS.iter() {
        writeln!(text,"@{}",profile.name).unwrap();
        for (section,key) in profile.reset_keys() {
            writeln!(text,"-{section}|{key}").unwrap();
        }
        text.push_str(&profile.settings.to_toml());
        text.push('\n');
    }
    std::fs::write(std::env::args_os().nth(1).expect("profile destination"),text).unwrap();
}
