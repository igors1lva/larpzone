//! `LARP_MIP_BIAS`: opt-in texture LOD bias policy for the title's dynamic
//! samplers (`CreateSamplerX` / `CreateSampler`), off by default.
//!
//! Adapted from `VictoryX-dev/Revive` `mip_bias.rs` / `skuza-oss/vodka`
//! (GPL-3.0-or-later), with console secondary-bias deduplication so enabling
//! `auto` / `auto-soft` never double-biases samplers that already carry the
//! title's `LOD_BIAS_SEC` upscaler bias in word 12.
//!
//! Modes (`LARP_MIP_BIAS`):
//! - unset / `off`: leaves the title's own bias untouched.
//! - `auto`: `NativeBias + log2(render / display) - 1.0` while an upscaler is active.
//! - `auto-soft`: `NativeBias + log2(render / display)` (AMD FSR soft bound without shimmer).
//! - `<number>` (e.g. `-0.5`, `+0.5`): adds an explicit offset on top of `MipLODBias`.

use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, AtomicU32, Ordering::Relaxed};

use windows::Win32::Graphics::Direct3D12::*;

/// Environment variable configuring the LOD mip-bias policy.
pub(crate) const SWITCH: &str = "LARP_MIP_BIAS";

/// Maximum magnitude of an explicit offset (spans the D3D12 clamp range).
const MAX_OFFSET: f32 = 16.0;

#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) enum Mode {
    Off,
    Auto,
    AutoSoft,
    Offset(f32),
}

/// Parses a `LARP_MIP_BIAS` string; returns `None` for invalid text.
pub(crate) fn parse(value: &str) -> Option<Mode> {
    let value = value.trim();
    let value = value
        .strip_prefix('"')
        .and_then(|v| v.strip_suffix('"'))
        .unwrap_or(value)
        .trim();
    if value.is_empty()
        || value.eq_ignore_ascii_case("off")
        || value.eq_ignore_ascii_case("false")
        || value.eq_ignore_ascii_case("no")
    {
        return Some(Mode::Off);
    }
    if value.eq_ignore_ascii_case("auto") {
        return Some(Mode::Auto);
    }
    if value.eq_ignore_ascii_case("auto-soft") || value.eq_ignore_ascii_case("soft") {
        return Some(Mode::AutoSoft);
    }
    value
        .parse::<f32>()
        .ok()
        .filter(|v| v.is_finite())
        .map(|v| Mode::Offset(v.clamp(-MAX_OFFSET, MAX_OFFSET)))
}

fn mode() -> Mode {
    static MODE: OnceLock<Mode> = OnceLock::new();
    *MODE.get_or_init(|| match std::env::var_os(SWITCH) {
        None => Mode::Off,
        Some(value) => match value.to_str() {
            Some(text) => parse(text).unwrap_or_else(|| {
                tracing::warn!(
                    value = %text,
                    "LARP_MIP_BIAS: invalid value; leaving the title's bias unchanged (said once)"
                );
                Mode::Off
            }),
            None => Mode::Off,
        },
    })
}

/// The largest render/display ratio across width and height.
pub(crate) fn ratio_from_dimensions(render: [u32; 2], display: [u32; 2]) -> Option<f32> {
    if render.contains(&0) || display.contains(&0) {
        return None;
    }
    let ratio = (render[0] as f32 / display[0] as f32).max(render[1] as f32 / display[1] as f32);
    (ratio.is_finite() && ratio > 0.0).then_some(ratio)
}

/// Single-atomic coherent render/display ratio published once per upscaler dispatch.
pub(crate) struct RatioSnapshot(AtomicU32);

impl RatioSnapshot {
    pub(crate) const fn new() -> Self {
        Self(AtomicU32::new(0))
    }

    pub(crate) fn publish(&self, render: [u32; 2], display: [u32; 2]) {
        let bits = ratio_from_dimensions(render, display)
            .unwrap_or(0.0)
            .to_bits();
        self.0.store(bits, Relaxed);
    }

    pub(crate) fn load(&self) -> Option<f32> {
        let ratio = f32::from_bits(self.0.load(Relaxed));
        (ratio.is_finite() && ratio > 0.0).then_some(ratio)
    }
}

pub(crate) static RATIO: RatioSnapshot = RatioSnapshot::new();

fn describe(mode: Mode) -> String {
    match mode {
        Mode::Off => "off".into(),
        Mode::Auto => "auto (NativeBias + log2(render/display) - 1.0)".into(),
        Mode::AutoSoft => "auto-soft (NativeBias + log2(render/display))".into(),
        Mode::Offset(v) => format!("offset {v:+.3}"),
    }
}

/// Computes the LOD offset for `mode` given `ratio = render / display`.
pub(crate) fn offset(mode: Mode, ratio: Option<f32>) -> f32 {
    let log_ratio = ratio
        .filter(|r| r.is_finite() && *r > 0.0)
        .map(f32::log2);
    let value = match mode {
        Mode::Off => 0.0,
        Mode::Auto => log_ratio.map_or(0.0, |l| l - 1.0),
        Mode::AutoSoft => log_ratio.unwrap_or(0.0),
        Mode::Offset(v) => v,
    };
    if value.is_finite() {
        value.clamp(-MAX_OFFSET, MAX_OFFSET)
    } else {
        0.0
    }
}

fn apply_mode(
    mut desc: D3D12_SAMPLER_DESC,
    mode: Mode,
    ratio: Option<f32>,
    native_bias: Option<f32>,
) -> D3D12_SAMPLER_DESC {
    if mode == Mode::Off {
        return desc;
    }
    let delta = offset(mode, ratio);
    if matches!(mode, Mode::Auto | Mode::AutoSoft) && ratio.is_none() {
        return desc;
    }
    if matches!(mode, Mode::Offset(_)) && delta == 0.0 {
        return desc;
    }

    let filter = desc.Filter.0 as u32;
    let reduction = (filter >> 7) & 3;
    if reduction == 1
        || desc.ComparisonFunc != D3D12_COMPARISON_FUNC_NEVER
        || reduction != 0
        || desc.MinLOD >= desc.MaxLOD
        || (filter & 0x40 == 0 && filter & 0x14 == 0)
    {
        return desc;
    }

    let base = match (mode, native_bias) {
        (Mode::Auto | Mode::AutoSoft, Some(native)) if native.is_finite() => native,
        (Mode::Auto | Mode::AutoSoft, Some(_)) => 0.0,
        _ if desc.MipLODBias.is_finite() => desc.MipLODBias,
        _ => 0.0,
    };
    desc.MipLODBias = (base + delta).clamp(D3D12_MIP_LOD_BIAS_MIN, D3D12_MIP_LOD_BIAS_MAX);
    desc
}

/// Applies the configured `LARP_MIP_BIAS` policy to a console sampler
/// descriptor built by [`crate::sampler::console`]. `native_bias` is console
/// word 11 (before console word 12 `LOD_BIAS_SEC` was added).
pub(crate) fn adjust_console(desc: D3D12_SAMPLER_DESC, native_bias: f32) -> D3D12_SAMPLER_DESC {
    let m = mode();
    if m == Mode::Off {
        return desc;
    }
    let ratio = matches!(m, Mode::Auto | Mode::AutoSoft)
        .then(crate::dlss::mip_bias_ratio)
        .flatten();
    let out = apply_mode(desc, m, ratio, Some(native_bias));
    static LOGGED: AtomicBool = AtomicBool::new(false);
    if !LOGGED.load(Relaxed) && !LOGGED.swap(true, Relaxed) {
        tracing::info!(
            mode = %describe(m),
            offset = offset(m, ratio),
            render_display_ratio = ratio.unwrap_or(0.0),
            "LARP_MIP_BIAS: active"
        );
    }
    out
}
