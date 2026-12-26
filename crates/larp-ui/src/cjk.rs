//! On-demand BMP glyphs from the system. Only the normal atlas entries survive
//! a cache miss. No font files are redistributed or parsed in their entirety.
use std::ptr::null_mut;
use std::sync::OnceLock;

#[repr(C)]
#[derive(Default)]
struct Glyph {
    width: u32,
    height: u32,
    x: i32,
    y: i32,
    advance: i16,
    dy: i16,
}

type Handle = *mut std::ffi::c_void;
#[link(name = "gdi32")]
unsafe extern "system" {
    fn CreateCompatibleDC(dc: Handle) -> Handle;
    fn CreateFontW(
        height: i32,
        width: i32,
        esc: i32,
        orient: i32,
        weight: i32,
        italic: u32,
        underline: u32,
        strike: u32,
        charset: u32,
        output: u32,
        clip: u32,
        quality: u32,
        pitch: u32,
        name: *const u16,
    ) -> Handle;
    fn SelectObject(dc: Handle, obj: Handle) -> Handle;
    fn GetGlyphIndicesW(
        dc: Handle,
        chars: *const u16,
        count: i32,
        glyphs: *mut u16,
        flags: u32,
    ) -> u32;
    fn GetGlyphOutlineW(
        dc: Handle,
        c: u32,
        format: u32,
        gm: *mut Glyph,
        size: u32,
        out: *mut u8,
        transform: *const i32,
    ) -> u32;
    fn DeleteObject(obj: Handle) -> i32;
    fn DeleteDC(dc: Handle) -> i32;
}

pub fn raster(c: char, px: f32, bold: bool) -> Option<(fontdue::Metrics, Vec<u8>)> {
    if !(0x3000..=0xffff).contains(&(c as u32)) {
        return None;
    }
    static FACE: OnceLock<Option<&str>> = OnceLock::new();
    let face = (*FACE.get_or_init(|| {
        [
            "Microsoft YaHei UI",
            "SimHei",
            "SimSun",
            "Microsoft JhengHei",
        ]
        .into_iter()
        .find(|face| draw(face, '简', 18, false).is_some())
    }))?;
    draw(face, c, (px.round() as i32).clamp(1, 256), bold)
}

fn draw(face: &str, c: char, px: i32, bold: bool) -> Option<(fontdue::Metrics, Vec<u8>)> {
    let name: Vec<u16> = face.encode_utf16().chain([0]).collect();
    // SAFETY: DC and selected font are local to this call. Both are released on
    // every return path. The face is NUL terminated, the transform is the
    // identity MAT2 in Windows 16.16 format and the output size comes from GDI.
    unsafe {
        let dc = CreateCompatibleDC(null_mut());
        if dc.is_null() {
            return None;
        }
        let font = CreateFontW(
            -px,
            0,
            0,
            0,
            if bold { 600 } else { 400 },
            0,
            0,
            0,
            1,
            4,
            0,
            4,
            0,
            name.as_ptr(),
        );
        if font.is_null() {
            DeleteDC(dc);
            return None;
        }
        let old = SelectObject(dc, font);
        let result = (|| {
            let mut index = 0u16;
            if old.is_null()
                || GetGlyphIndicesW(dc, &(c as u16), 1, &mut index, 1) != 1
                || index == 0xffff
            {
                return None;
            }
            let identity = [65536i32, 0, 0, 65536];
            let mut gm = Glyph::default();
            // GGO_GRAY8_BITMAP, 65 levels, DWORD-aligned scanlines.
            let size = GetGlyphOutlineW(dc, c as u32, 6, &mut gm, 0, null_mut(), identity.as_ptr());
            if size == 0 || size > 1024 * 1024 {
                return None;
            }
            let mut pixels = vec![0u8; size as usize];
            if GetGlyphOutlineW(
                dc,
                c as u32,
                6,
                &mut gm,
                size,
                pixels.as_mut_ptr(),
                identity.as_ptr(),
            ) != size
            {
                return None;
            }
            let (w, h) = (gm.width as usize, gm.height as usize);
            let stride = (w + 3) & !3;
            if w == 0 || h == 0 || stride.checked_mul(h)? > pixels.len() {
                return None;
            }
            for y in 0..h {
                for x in 0..w {
                    pixels[y * w + x] = pixels[y * stride + x].saturating_mul(4);
                }
            }
            pixels.truncate(w * h);
            Some((
                fontdue::Metrics {
                    width: w,
                    height: h,
                    xmin: gm.x,
                    ymin: gm.y - h as i32,
                    advance_width: gm.advance as f32,
                    ..Default::default()
                },
                pixels,
            ))
        })();
        if !old.is_null() {
            SelectObject(dc, old);
        }
        DeleteDC(dc);
        DeleteObject(font);
        result
    }
}
