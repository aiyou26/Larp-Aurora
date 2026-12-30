//! Optional OpenRR direct D3D12 backend. ABI per OpenNeuralRendering/OpenRR
//! runtime/include/opennr_rr_api.h (v0.2.4). No interposer, Vulkan queue or model here.
use crate::host::HostList;
use std::ffi::{OsStr, c_void};
use std::os::windows::ffi::OsStrExt;
use std::path::Path;
use std::ptr::{null, null_mut};
use std::sync::{
    Arc, Mutex, OnceLock,
    atomic::{AtomicBool, AtomicU8, Ordering::Relaxed},
};
use windows::Win32::Graphics::Direct3D12::{ID3D12CommandAllocator, ID3D12Resource};
use windows::core::Interface;

type Ptr = *mut c_void;
type Notify = unsafe extern "C" fn(Ptr);
type Pair = unsafe extern "C" fn(Ptr, Ptr);
const D3D12: u32 = 1;
const READY: u32 = 1;
const BUSY: i32 = -5;

#[repr(C)]
struct Create {
    size: u32,
    mode: u32,
    device: Ptr,
    max_render: [u32; 2],
    output: [u32; 2],
    model: *const u16,
    cache: *const u16,
    data: *const u16,
    log: *const u16,
    backend: u32,
    vk: Ptr,
    compiler: u32,
}
#[repr(C)]
#[derive(Clone, Copy, Default)]
struct Tex {
    resource: Ptr,
    state: u32,
    origin: [u32; 2],
}
impl Tex {
    fn new(resource: &ID3D12Resource, state: u32) -> Self {
        Self {
            resource: resource.as_raw(),
            state,
            origin: [0; 2],
        }
    }
}
#[repr(C)]
struct Frame {
    size: u32,
    flags: u32,
    render: [u32; 2],
    jitter: [f32; 2],
    mv_scale: [f32; 2],
    matrices: [[[f32; 4]; 4]; 2],
    color: Tex,
    diffuse: Tex,
    specular: Tex,
    normals: Tex,
    roughness: Tex,
    depth: Tex,
    motion: Tex,
    hit: Tex,
    ray: Tex,
    output: Tex,
    optional: [Tex; 4],
    mask_scale: f32,
    tail: [Tex; 5],
}
#[repr(C)]
struct Info {
    size: u32,
    state: u32,
    mode: u32,
    frames: u32,
    timings: [f32; 2],
    dimensions: [u32; 4],
    source: [u8; 260],
    message: [u8; 256],
    backend: u32,
    backend_message: [u8; 124],
    compiler: u32,
    compiler_message: [u8; 124],
}
#[repr(C)]
#[derive(Default)]
struct Api4 {
    abi: u32,
    check: usize,
    create: Option<unsafe extern "C" fn(*const Create, *mut Ptr) -> i32>,
    destroy: Option<unsafe extern "C" fn(Ptr) -> i32>,
    split: [usize; 5],
    info: Option<unsafe extern "C" fn(Ptr, *mut Info) -> i32>,
    error: Option<unsafe extern "C" fn(*mut u8, u32) -> i32>,
    hop: [usize; 4],
    backend: Option<unsafe extern "C" fn(Ptr, *mut u32) -> i32>,
    record: Option<unsafe extern "C" fn(Ptr, *const Frame, Ptr, u32, Ptr, *mut Ptr) -> i32>,
    post: usize,
}
const _: () = {
    assert!(size_of::<Create>() == 88 && size_of::<Frame>() == 624);
    assert!(size_of::<Info>() == 812 && size_of::<Api4>() == 144);
};
struct Api {
    v: Api4,
    bind: Pair,
    release: Notify,
    reset_alloc: Notify,
    release_alloc: Notify,
}
static API: OnceLock<Option<Api>> = OnceLock::new();
const FALLBACK: u8 = 0;
const BUILDING: u8 = 1;
const RECORDED: u8 = 2;
static LAST_FRAME: AtomicU8 = AtomicU8::new(FALLBACK);

fn classify(last: u8, paused: bool, live: bool) -> larp_ingame_ui::telemetry::RrHealth {
    use larp_ingame_ui::telemetry::RrHealth;
    match (live, paused, last) {
        (false, _, _) => RrHealth::Fallback,
        (_, true, _) => RrHealth::Paused,
        (_, _, BUILDING) => RrHealth::Warming,
        (_, _, RECORDED) => RrHealth::OpenRr,
        _ => RrHealth::Fallback,
    }
}

pub(super) fn health() -> larp_ingame_ui::telemetry::RrHealth {
    classify(LAST_FRAME.load(Relaxed), paused(), crate::gbuffer::watching())
}

// Session-only override. Keep the context, resources and allocator notifications
// alive across a pause. The input thread never calls the foreign runtime.
#[derive(Default)]
struct Switch {
    held: AtomicBool,
    paused: AtomicBool,
}

static SWITCH: Switch = Switch { held: AtomicBool::new(false), paused: AtomicBool::new(false) };

impl Switch {
    fn key(&self, down: bool, eligible: bool) -> Option<bool> {
        if !down {
            if self.held.load(Relaxed) {
                self.held.store(false, Relaxed);
            }
            return None;
        }
        if self.held.swap(true, Relaxed) || !eligible {
            return None;
        }
        Some(!self.paused.fetch_xor(true, Relaxed))
    }
}

/// Consume F2 only while the active AMD FSR context has an OpenRR companion.
pub fn hotkey(down: bool, focused: bool) -> bool {
    let eligible = down && focused && requested() && super::effective_upscaler() == super::FSR
        && crate::gbuffer::watching() && !super::rr_broken();
    if let Some(paused) = SWITCH.key(down, eligible) {
        tracing::info!(paused, "OpenRR: F2, apply at next upscale");
    }
    eligible
}

pub(super) fn paused() -> bool {
    SWITCH.paused.load(Relaxed)
}

pub fn active() -> bool {
    health() == larp_ingame_ui::telemetry::RrHealth::OpenRr
}
pub(super) fn requested() -> bool {
    static WANTED: OnceLock<bool> = OnceLock::new();
    *WANTED
        .get_or_init(|| std::env::var_os("LARP_AURORA_OPENRR").as_deref() == Some(OsStr::new("1")))
        && crate::host::host().is_some_and(|h| h.is_amd())
}
fn wide(p: &Path) -> Vec<u16> {
    p.as_os_str().encode_wide().chain([0]).collect()
}
fn message(bytes: &[u8]) -> String {
    String::from_utf8_lossy(bytes.split(|&b| b == 0).next().unwrap_or_default()).into_owned()
}
impl Api {
    fn load(dll: &Path) -> Option<Self> {
        use windows_sys::Win32::System::LibraryLoader::{
            GetProcAddress, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR, LOAD_LIBRARY_SEARCH_SYSTEM32,
            LoadLibraryExW,
        };
        // SAFETY: absolute private component path, no CWD search. Keep the module
        // loaded for late allocator retirement, including past the last context.
        let module = unsafe {
            LoadLibraryExW(
                wide(dll).as_ptr(),
                null_mut(),
                LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32,
            )
        };
        if module.is_null() {
            return None;
        }
        macro_rules! export {
            ($name:expr,$ty:ty) => {{
                // SAFETY: exported C signatures in opennr_rr_api.h.
                unsafe {
                    std::mem::transmute::<_, $ty>(GetProcAddress(module, $name.as_ptr().cast())?)
                }
            }};
        }
        let get = export!(c"OnrRrGetApi", unsafe extern "C" fn(u32, *mut Api4) -> i32);
        let mut v = Api4::default();
        // SAFETY: ABI 4 writes exactly Api4.
        if unsafe { get(4, &mut v) } != 0 || v.abi != 4 {
            return None;
        }
        v.create?;
        v.destroy?;
        v.info?;
        v.backend?;
        v.record?;
        v.error?;
        Some(Self {
            v,
            bind: export!(c"OnrRrNotifyD3d12ListReset", Pair),
            release: export!(c"OnrRrNotifyD3d12ListReleased", Notify),
            reset_alloc: export!(c"OnrRrNotifyD3d12AllocatorReset", Notify),
            release_alloc: export!(c"OnrRrNotifyD3d12AllocatorReleased", Notify),
        })
    }
    fn error(&self) -> String {
        let mut data = [0; 512];
        // SAFETY: caller-owned byte buffer.
        unsafe {
            self.v.error.unwrap()(data.as_mut_ptr(), data.len() as u32);
        }
        message(&data)
    }
}
pub(crate) fn allocator(a: &ID3D12CommandAllocator, released: bool) {
    if let Some(Some(api)) = API.get() {
        // SAFETY: the pool holds the allocator through this notification.
        unsafe {
            (if released {
                api.release_alloc
            } else {
                api.reset_alloc
            })(a.as_raw())
        }
    }
}
pub(crate) fn release_list(list: Ptr) {
    if let Some(Some(api)) = API.get() {
        // SAFETY: used only as an identity key by the runtime.
        unsafe { (api.release)(list) }
    }
}

#[derive(Default)]
struct History {
    consecutive: bool,
    warming: bool,
    disabled: bool,
    warned: bool,
    reported: bool,
}
impl History {
    fn begin(&mut self, paused: bool, reset: bool) -> Option<bool> {
        if paused || self.disabled {
            self.consecutive = false;
            return None;
        }
        Some(reset || !self.consecutive)
    }
}

pub(crate) struct Engine {
    api: &'static Api,
    handle: usize,
    max: [u32; 2],
    output: [u32; 2],
    history: Mutex<History>,
}
impl Drop for Engine {
    fn drop(&mut self) {
        // SAFETY: every submitted list retains an Arc through GPU completion.
        unsafe {
            self.api.v.destroy.unwrap()(self.handle as Ptr);
        }
    }
}
pub(crate) fn create(max: [u32; 2], output: [u32; 2]) -> Option<Arc<Engine>> {
    if !requested() {
        return None;
    }
    LAST_FRAME.store(BUILDING, Relaxed);
    match Engine::start(max, output) {
        Ok(engine) => {
            tracing::info!(?max, ?output, "OpenRR: building, using FSR until ready");
            Some(Arc::new(engine))
        }
        Err(reason) => {
            LAST_FRAME.store(FALLBACK, Relaxed);
            tracing::warn!(reason, "OpenRR: using FSR");
            None
        }
    }
}
pub(crate) struct Inputs<'a> {
    pub textures: [Option<&'a ID3D12Resource>; 7],
    pub states: [u32; 7],
    pub render: [u32; 2],
    pub output: [u32; 2],
    pub jitter: [f32; 2],
    pub mv_scale: [f32; 2],
    pub planes: [f32; 2],
    pub fov: f32,
    pub inverted: bool,
    pub jittered: bool,
    pub reset: bool,
    pub sources: (usize, usize),
}
fn fits(render: [u32; 2], max: [u32; 2], output: [u32; 2], expected: [u32; 2]) -> bool {
    (output == [0, 0] || output == expected)
        && (0..2).all(|i| render[i] > 0 && render[i] <= max[i] && render[i] <= expected[i])
}
fn flags(reset: bool, inverted: bool, jittered: bool) -> u32 {
    // Hardware depth, signed world normals, roughness in alpha.
    2 | 16 | u32::from(reset) | (u32::from(inverted) << 2) | (u32::from(jittered) << 3)
}
impl Engine {
    fn start(max: [u32; 2], output: [u32; 2]) -> Result<Self, &'static str> {
        let exe = std::env::current_exe().map_err(|_| "executable path unavailable")?;
        let bin = exe.parent().ok_or("no bin folder")?;
        let root = bin.join("openrr");
        let path = [
            root.join("nvngx_dlssd.dll"),
            bin.join("dlss/nvngx_dlssd.dll"),
        ]
        .into_iter()
        .find(|p| p.is_file())
        .ok_or("missing nvngx_dlssd.dll")?;
        let cache = bin.join("cache/openrr");
        std::fs::create_dir_all(&cache).map_err(|_| "cannot create local cache")?;
        let api = API
            .get_or_init(|| Api::load(&root.join("OpenNrRrRuntime.dll")))
            .as_ref()
            .ok_or("missing runtime or incompatible ABI")?;
        let host = crate::host::host().ok_or("no device")?;
        let (model, cache, data) = (wide(&path), wide(&cache), wide(&root.join("opennr-rr")));
        let desc = Create {
            size: size_of::<Create>() as u32,
            mode: 0,
            device: host.device.as_raw(),
            max_render: max,
            output,
            model: model.as_ptr(),
            cache: cache.as_ptr(),
            data: data.as_ptr(),
            log: null(),
            backend: D3D12,
            vk: null_mut(),
            compiler: 0,
        };
        let mut handle = null_mut();
        // SAFETY: all strings and the device remain live throughout Create.
        let code = unsafe { api.v.create.unwrap()(&desc, &mut handle) };
        if code != 0 || handle.is_null() {
            tracing::warn!(code,reason=%api.error(),"OpenRR: Create refused");
            return Err("runtime refused GPU, driver or input");
        }
        Ok(Self {
            api,
            handle: handle as usize,
            max,
            output,
            history: Mutex::default(),
        })
    }
    pub(crate) fn missed(&self) {
        self.history
            .lock()
            .unwrap_or_else(|e| e.into_inner())
            .consecutive = false;
        LAST_FRAME.store(FALLBACK, Relaxed);
    }
    pub(crate) fn record(self: &Arc<Self>, list: &HostList, i: Inputs<'_>) -> Option<bool> {
        let mut h = self.history.lock().unwrap_or_else(|e| e.into_inner());
        let Some(reset) = h.begin(paused(), i.reset) else {
            LAST_FRAME.store(FALLBACK, Relaxed);
            return None;
        };
        h.warming = false;
        let result = self.try_record(list, &i, reset, &mut h);
        h.consecutive = result.is_ok();
        let state = if h.consecutive { RECORDED } else if h.warming { BUILDING } else { FALLBACK };
        LAST_FRAME.store(state, Relaxed);
        match result {
            Ok(()) => {
                if !h.reported {
                    tracing::info!(render=?i.render,output=?self.output,"OpenRR: D3D12 reconstruction recorded");
                    h.reported = true;
                }
                Some(reset)
            }
            Err(reason) => {
                if !h.warned || h.disabled {
                    tracing::warn!(reason, "OpenRR: FSR fallback");
                    h.warned = true;
                }
                None
            }
        }
    }
    fn try_record(
        self: &Arc<Self>,
        list: &HostList,
        i: &Inputs<'_>,
        reset: bool,
        h: &mut History,
    ) -> Result<(), &'static str> {
        let api = self.api;
        let ctx = self.handle as Ptr;
        // SAFETY: plain numeric C struct, access to context serialized by history.
        let mut info: Info = unsafe { std::mem::zeroed() };
        info.size = size_of::<Info>() as u32;
        let mut backend = 0;
        if unsafe { api.v.info.unwrap()(ctx, &mut info) } != 0
            || info.state > READY
            || unsafe { api.v.backend.unwrap()(ctx, &mut backend) } != 0
            || backend != D3D12
        {
            h.disabled = true;
            tracing::warn!(backend,reason=%message(&info.message),"OpenRR: D3D12 unavailable");
            return Err("session disabled");
        }
        if info.state != READY {
            h.warming = true;
            return Err("warming up");
        }
        if !fits(i.render, self.max, i.output, self.output) {
            return Err("unexpected dimensions");
        }
        let alloc = list.openrr_allocator().ok_or("no recording allocator")?;
        let tex = |index: usize| -> Result<Tex, &'static str> {
            let r = i.textures[index].ok_or("missing resource")?;
            // SAFETY: host resources resolved and held by the FSR dispatch.
            let desc = unsafe { r.GetDesc() };
            let size = if index == 6 { self.output } else { i.render };
            if desc.Width < u64::from(size[0]) || desc.Height < size[1] {
                return Err("undersized texture");
            }
            Ok(Tex::new(
                r,
                crate::ffx::texture_legacy_state(i.states[index])
                    .ok_or("unknown resource state")?,
            ))
        };
        let (color, depth, motion, output) = (tex(0)?, tex(1)?, tex(2)?, tex(6)?);
        let (guides, matrices) = super::rr_inputs(
            [i.render, self.output],
            i.planes,
            i.fov,
            i.inverted,
            None,
            i.sources,
        )?;
        let sizes = guides.targets.map(|t| {
            (!t.is_null())
                .then(|| crate::resource::host_resource(t))
                .flatten()
                .map(|r| {
                    // SAFETY: read-only query before resolving aliases.
                    let d = unsafe { r.GetDesc() };
                    [d.Width, u64::from(d.Height)]
                })
        });
        if !crate::gbuffer::guides_cover(sizes, i.render) {
            return Err("incomplete G-buffer");
        }
        let plan =
            super::plan_rr_guides(list, guides.targets).map_err(|_| "undefined guide layout")?;
        let [Some(a), Some(n), Some(s)] = guides
            .targets
            .map(|t| super::input_resource(list, t).inspect(|r| list.keep(*r)))
        else {
            return Err("missing G-buffer");
        };
        let restore = super::transition_rr_guides(list, &plan);
        let decoded = crate::rrdecode::record(
            list,
            [a, n, s],
            guides.albedo_srgb,
            i.render,
            i.textures[1],
            i.planes,
            i.inverted,
            &matrices,
        );
        drop(restore);
        let (out, has_hit) = decoded.map_err(|_| "guide decode failed")?;
        let frame = Frame {
            size: size_of::<Frame>() as u32,
            flags: flags(reset, i.inverted, i.jittered),
            render: i.render,
            jitter: i.jitter,
            mv_scale: i.mv_scale,
            matrices,
            color,
            depth,
            motion,
            output,
            diffuse: Tex::new(&out.albedo, 0xc0),
            specular: Tex::new(&out.specular, 0xc0),
            normals: Tex::new(&out.normal_roughness, 0xc0),
            roughness: Tex::default(),
            hit: if has_hit {
                Tex::new(&out.hit_distance, 0xc0)
            } else {
                Tex::default()
            },
            ray: Tex::default(),
            optional: [Tex::default(); 4],
            mask_scale: 1.0,
            tail: [Tex::default(); 5],
        };
        crate::barriers::flush(list);
        list.hold(Box::new(self.clone()));
        list.hold(Box::new(out));
        let mut job = null_mut();
        // SAFETY: bind lazily at first use on each recording, including lists
        // created before the DLL was loaded. No edit hop, the whole frame is inline.
        let code = list.foreign(|| unsafe {
            (api.bind)(list.list.as_raw(), alloc);
            api.v.record.unwrap()(ctx, &frame, list.list.as_raw(), 0, null_mut(), &mut job)
        });
        if code != 0 || !job.is_null() {
            if code != BUSY {
                h.disabled = true;
                tracing::warn!(code,reason=%api.error(),"OpenRR: Record failed");
            }
            return Err("recording unavailable");
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn openrr_f2_requires_a_focused_rising_edge() {
        let switch = Switch::default();
        assert_eq!(switch.key(true, false), None);
        assert_eq!(switch.key(true, true), None);
        assert_eq!(switch.key(false, false), None);
        assert_eq!(switch.key(true, true), Some(true));
        assert_eq!(switch.key(true, true), None);
        assert!(switch.paused.load(Relaxed));
        switch.key(false, true);
        assert_eq!(switch.key(true, true), Some(false));
        assert!(!switch.paused.load(Relaxed));
    }

    #[test]
    fn openrr_f2_resume_resets_once_and_never_revives_a_failed_context() {
        let mut h = History { consecutive: true, ..Default::default() };
        assert_eq!(h.begin(false, false), Some(false));
        assert_eq!(h.begin(true, false), None);
        assert_eq!(h.begin(false, false), Some(true));
        h.consecutive = true;
        assert_eq!(h.begin(false, false), Some(false));
        assert_eq!(h.begin(false, true), Some(true));
        h.disabled = true;
        assert_eq!(h.begin(true, false), None);
        assert_eq!(h.begin(false, false), None);
    }

    #[test]
    fn openrr_hud_distinguishes_recorded_paused_warmup_and_fallback() {
        use larp_ingame_ui::telemetry::RrHealth;
        assert_eq!(classify(RECORDED, false, true), RrHealth::OpenRr);
        assert_eq!(classify(RECORDED, true, true), RrHealth::Paused);
        assert_eq!(classify(BUILDING, false, true), RrHealth::Warming);
        assert_eq!(classify(FALLBACK, false, true), RrHealth::Fallback);
        assert_eq!(classify(RECORDED, false, false), RrHealth::Fallback);
    }

    #[test]
    fn openrr_api_layout() {
        use std::mem::offset_of;
        assert_eq!(offset_of!(Api4, record), 128);
        assert_eq!(offset_of!(Api4, info), 72);
        assert_eq!(offset_of!(Frame, output), 376);
        assert_eq!(offset_of!(Create, cache), 40);
        assert_eq!(offset_of!(Info, backend), 556);
    }
    #[test]
    fn openrr_dynamic_resolution_and_flags() {
        let max = [2560, 1440];
        let out = [3840, 2160];
        assert!(fits(max, max, out, out));
        assert!(fits([1280, 720], max, [0, 0], out));
        assert!(!fits([0, 720], max, out, out));
        assert!(!fits([2561, 1440], max, out, out));
        assert!(!fits(max, max, [1920, 1080], out));
        assert_eq!(flags(true, true, true), 31);
        assert_eq!(flags(false, false, false), 18);
    }
}
