//! Additional art for live keyboard prompts. Keep the ordinary key caps intact.
use std::sync::atomic::{AtomicU8, Ordering::Relaxed};

use super::{BLACK, Contour, Edge, Icons, Point, WHITE, cap, gfx};

pub(super) const MARKER: &[u8] = b"larp_look.Scroll";
pub(super) const PLATFORM: &[u8] = b"platform_scroll";

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(u8)]
pub enum WheelScene {
    #[default]
    Off,
    Weapons,
    Vehicle,
    Zoom,
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum Direction {
    Up,
    Down,
    Both,
}

pub(super) struct Icon {
    pub number: u32,
    pub probe: &'static [u8],
    scene: WheelScene,
    direction: Direction,
}

pub(super) const ICONS: [Icon; 5] = [
    Icon { number: 35, probe: b"larp_look.W35", scene: WheelScene::Weapons, direction: Direction::Up },
    Icon { number: 37, probe: b"larp_look.W37", scene: WheelScene::Weapons, direction: Direction::Down },
    Icon { number: 34, probe: b"larp_look.W34", scene: WheelScene::Vehicle, direction: Direction::Up },
    Icon { number: 36, probe: b"larp_look.W36", scene: WheelScene::Vehicle, direction: Direction::Down },
    Icon { number: 10, probe: b"larp_look.W10", scene: WheelScene::Zoom, direction: Direction::Both },
];

// The input poll publishes a scene. The UI reads it without a callback into
// the input or overlay threads. A missing icon keeps the device's own glyph.
static SCENE: AtomicU8 = AtomicU8::new(WheelScene::Off as u8);

pub fn set_wheel_scene(scene: WheelScene) {
    if SCENE.load(Relaxed) != scene as u8 {
        SCENE.store(scene as u8, Relaxed);
    }
}

pub(super) fn active(icon: &Icon) -> bool {
    SCENE.load(Relaxed) == icon.scene as u8
}

// A mouse outline and a solid wheel beside one or two bold arrows, in
// the same 64-pixel vector cell as the keyboard legends. No font dependency.
fn drawing(direction: Direction) -> Vec<Contour> {
    let ring = |x0, y0, x1, y1, r, hole| {
        let p = |x, y| Point { x, y: if hole { y0 + y1 - y } else { y } };
        let turn = |x, y, a, b| Edge::Curve { control: p(x, y), to: p(a, b) };
        Contour {
            start: p(x0 + r, y0),
            edges: vec![
                Edge::Line(p(x1 - r, y0)), turn(x1, y0, x1, y0 + r),
                Edge::Line(p(x1, y1 - r)), turn(x1, y1, x1 - r, y1),
                Edge::Line(p(x0 + r, y1)), turn(x0, y1, x0, y1 - r),
                Edge::Line(p(x0, y0 + r)), turn(x0, y0, x0 + r, y0),
            ],
        }
    };
    let mut art = vec![
        ring(146, 181, 726, 1099, 265, false),
        ring(236, 271, 636, 1009, 180, true),
        ring(368, 336, 504, 614, 62, false),
    ];
    let both = direction == Direction::Both;
    for down in [false, true] {
        if !both && down != (direction == Direction::Down) {
            continue;
        }
        let tip = if both { 158 } else { 240 };
        let tail = if both { 580 } else { 1040 };
        let p = |x, y| Point { x: if down { 1910 - x } else { x }, y: if down { 1280 - y } else { y } };
        let start = p(955, tip);
        art.push(Contour {
            start,
            edges: [p(1155, tip + 246), p(1020, tip + 246), p(1020, tail),
                    p(890, tail), p(890, tip + 246), p(755, tip + 246), start]
                .into_iter().map(Edge::Line).collect(),
        });
    }
    art
}

pub(super) fn artwork(keys: &Icons<'_>) -> Option<(Vec<u8>, u64)> {
    let mut shapes = Vec::new();
    let mut mask = 0;
    for (number, ids) in &keys.icons {
        let Some(icon) = ICONS.iter().find(|icon| icon.number == *number) else { continue };
        let [back, front, rest @ ..] = ids.as_slice() else { continue };
        shapes.push(gfx::shape(*back, WHITE, &[cap()])?);
        shapes.push(gfx::shape(*front, BLACK, &drawing(icon.direction))?);
        for &id in rest {
            shapes.push(gfx::shape(id, BLACK, &[])?);
        }
        mask |= 1u64 << number;
    }
    if mask == 0 { return None; }
    Some((keys.movie.replace_shapes(&shapes)?, mask))
}
