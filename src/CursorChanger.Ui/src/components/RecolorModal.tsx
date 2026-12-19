import React, { useEffect, useState } from 'react';
import { Loader2, Palette, RotateCcw, X } from 'lucide-react';
import { bridge } from '../api/bridge';
import type { CursorPack, CursorPreviewData, RecolorOptions } from '../types';
import { AnimatedCursorPreview } from './AnimatedCursorPreview';
import { LiveHoverPad } from './LiveHoverPad';

interface Props {
  pack: CursorPack;
  initialPreviews: CursorPreviewData[];
  onClose: () => void;
  onError: (msg: string) => void;
  onSaved: (packName: string, applied: boolean, packs: any, state: any) => void;
}

const DUOTONE_PRESETS = [
  { label: 'Obsidian', fill: '#141417', outline: '#f4f4f5' },
  { label: 'Ivory', fill: '#f4f4f5', outline: '#18181b' },
  { label: 'Emerald', fill: '#0f1714', outline: '#34d399' },
  { label: 'Crimson', fill: '#1a1012', outline: '#fb7185' },
  { label: 'Amber', fill: '#1a1610', outline: '#fbbf24' },
  { label: 'Cobalt', fill: '#111521', outline: '#60a5fa' },
  { label: 'Violet', fill: '#181221', outline: '#c084fc' },
  { label: 'Sand', fill: '#26231f', outline: '#e7dfd3' },
];

export const RecolorModal: React.FC<Props> = ({
  pack,
  initialPreviews,
  onClose,
  onError,
  onSaved,
}) => {
  const [mode, setMode] = useState<'duotone' | 'hsl'>('duotone');
  const [fillHex, setFillHex] = useState('#141417');
  const [outlineHex, setOutlineHex] = useState('#34d399');
  const [hueShiftDeg, setHueShiftDeg] = useState(0);
  const [saturationScale, setSaturationScale] = useState(1.0);
  const [brightnessScale, setBrightnessScale] = useState(1.0);
  const [newPackName, setNewPackName] = useState(`${pack.name} — Custom`);

  const [previews, setPreviews] = useState<CursorPreviewData[]>(initialPreviews);
  const [loadingPreview, setLoadingPreview] = useState(false);
  const [saving, setSaving] = useState(false);

  const buildOptions = (): RecolorOptions => ({
    mode,
    hueShiftDeg,
    saturationScale,
    brightnessScale,
    fillHex,
    outlineHex,
  });

  useEffect(() => {
    let cancelled = false;
    const timer = window.setTimeout(async () => {
      setLoadingPreview(true);
      try {
        const res = await bridge.invoke<{ previews: CursorPreviewData[] }>(
          'recolor.preview',
          {
            packId: pack.id,
            options: buildOptions(),
            allRoles: false,
          }
        );
        if (!cancelled) setPreviews(res.previews || []);
      } catch {
        // Keep last preview
      } finally {
        if (!cancelled) setLoadingPreview(false);
      }
    }, 110);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [pack.id, mode, fillHex, outlineHex, hueShiftDeg, saturationScale, brightnessScale]);

  const handleSave = async (applyImmediately: boolean) => {
    setSaving(true);
    try {
      const res = await bridge.invoke<{ pack: CursorPack; packs: any; state: any }>(
        'recolor.save',
        {
          packId: pack.id,
          options: buildOptions(),
          newPackName: newPackName.trim() || `${pack.name} — Custom`,
          applyImmediately,
        }
      );
      onSaved(res.pack.name, applyImmediately, res.packs, res.state);
      onClose();
    } catch (err: any) {
      onError(err?.message || 'Failed to save recolored pack.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4">
      <div className="w-full max-w-2xl rounded-xl border border-[#2a2a30] bg-[#161619] shadow-2xl overflow-hidden flex flex-col max-h-[90vh]">
        {/* Header */}
        <div className="flex items-center justify-between px-5 py-4 border-b border-[#242429]">
          <div className="flex items-center gap-2.5">
            <Palette className="w-4 h-4 text-zinc-300" />
            <div>
              <h2 className="text-sm font-semibold text-zinc-100">
                Recolor Pack — {pack.name}
              </h2>
              <p className="text-[11px] text-zinc-500">
                Recolors every static .cur and animated .ani frame while preserving hotspots.
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-lg text-zinc-500 hover:text-zinc-200 hover:bg-[#232329] cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Body */}
        <div className="p-5 overflow-y-auto space-y-5">
          {/* Mode Segmented Control */}
          <div className="flex items-center justify-between gap-3">
            <div className="inline-flex rounded-lg bg-[#111114] border border-[#26262c] p-1">
              <button
                type="button"
                onClick={() => setMode('duotone')}
                className={`rounded-md px-3 py-1.5 text-xs font-medium transition cursor-pointer ${
                  mode === 'duotone'
                    ? 'bg-[#26262d] text-zinc-100'
                    : 'text-zinc-500 hover:text-zinc-300'
                }`}
              >
                Fill &amp; Outline Tint
              </button>
              <button
                type="button"
                onClick={() => setMode('hsl')}
                className={`rounded-md px-3 py-1.5 text-xs font-medium transition cursor-pointer ${
                  mode === 'hsl'
                    ? 'bg-[#26262d] text-zinc-100'
                    : 'text-zinc-500 hover:text-zinc-300'
                }`}
              >
                Hue / Saturation Shift
              </button>
            </div>

            <button
              type="button"
              onClick={() => {
                setHueShiftDeg(0);
                setSaturationScale(1.0);
                setBrightnessScale(1.0);
                setFillHex('#141417');
                setOutlineHex('#f4f4f5');
              }}
              className="inline-flex items-center gap-1 text-[11px] text-zinc-400 hover:text-zinc-200 cursor-pointer"
            >
              <RotateCcw className="w-3 h-3" /> Reset
            </button>
          </div>

          {/* Controls */}
          {mode === 'duotone' ? (
            <div className="space-y-4">
              <div className="grid grid-cols-2 gap-3">
                <label className="flex items-center justify-between rounded-lg border border-[#27272d] bg-[#121215] px-3 py-2.5">
                  <div>
                    <div className="text-xs font-medium text-zinc-200">Core / Fill</div>
                    <div className="text-[11px] text-zinc-500 uppercase">{fillHex}</div>
                  </div>
                  <input
                    type="color"
                    value={fillHex}
                    onChange={(e) => setFillHex(e.target.value)}
                    className="w-8 h-8 rounded border-0 bg-transparent cursor-pointer"
                  />
                </label>

                <label className="flex items-center justify-between rounded-lg border border-[#27272d] bg-[#121215] px-3 py-2.5">
                  <div>
                    <div className="text-xs font-medium text-zinc-200">Border / Accent</div>
                    <div className="text-[11px] text-zinc-500 uppercase">{outlineHex}</div>
                  </div>
                  <input
                    type="color"
                    value={outlineHex}
                    onChange={(e) => setOutlineHex(e.target.value)}
                    className="w-8 h-8 rounded border-0 bg-transparent cursor-pointer"
                  />
                </label>
              </div>

              <div className="flex flex-wrap gap-1.5">
                {DUOTONE_PRESETS.map((p) => (
                  <button
                    key={p.label}
                    type="button"
                    onClick={() => {
                      setFillHex(p.fill);
                      setOutlineHex(p.outline);
                    }}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-[#28282f] bg-[#1b1b20] hover:border-[#3c3c46] px-2.5 py-1.5 text-[11px] text-zinc-300 cursor-pointer"
                  >
                    <span
                      className="w-3 h-3 rounded-full border border-white/20"
                      style={{
                        background: `linear-gradient(135deg, ${p.fill} 50%, ${p.outline} 50%)`,
                      }}
                    />
                    {p.label}
                  </button>
                ))}
              </div>
            </div>
          ) : (
            <div className="space-y-3.5 rounded-lg border border-[#26262c] bg-[#121215] p-4">
              <div className="space-y-1.5">
                <div className="flex justify-between text-xs">
                  <span className="text-zinc-300">Hue Rotation</span>
                  <span className="text-zinc-500 font-mono">{hueShiftDeg}°</span>
                </div>
                <input
                  type="range"
                  min={-180}
                  max={180}
                  step={5}
                  value={hueShiftDeg}
                  onChange={(e) => setHueShiftDeg(Number(e.target.value))}
                  className="studio-slider w-full"
                />
              </div>

              <div className="space-y-1.5">
                <div className="flex justify-between text-xs">
                  <span className="text-zinc-300">Saturation</span>
                  <span className="text-zinc-500 font-mono">
                    {Math.round(saturationScale * 100)}%
                  </span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={2}
                  step={0.05}
                  value={saturationScale}
                  onChange={(e) => setSaturationScale(Number(e.target.value))}
                  className="studio-slider w-full"
                />
              </div>

              <div className="space-y-1.5">
                <div className="flex justify-between text-xs">
                  <span className="text-zinc-300">Brightness</span>
                  <span className="text-zinc-500 font-mono">
                    {Math.round(brightnessScale * 100)}%
                  </span>
                </div>
                <input
                  type="range"
                  min={0.45}
                  max={1.55}
                  step={0.05}
                  value={brightnessScale}
                  onChange={(e) => setBrightnessScale(Number(e.target.value))}
                  className="studio-slider w-full"
                />
              </div>
            </div>
          )}

          {/* Live Preview Strip */}
          <div className="space-y-2">
            <div className="flex items-center justify-between text-[11px] text-zinc-400">
              <span>Recolored Preview</span>
              {loadingPreview && <Loader2 className="w-3.5 h-3.5 animate-spin text-zinc-400" />}
            </div>
            <div className="checker-dark rounded-lg border border-[#27272d] p-3 grid grid-cols-4 gap-2">
              {(['Arrow', 'Hand', 'IBeam', 'Wait'] as const).map((role) => {
                const prev = previews.find((x) => x.role === role);
                return (
                  <div
                    key={role}
                    className="flex flex-col items-center justify-center gap-1 py-2 rounded-md bg-[#111114]/70"
                  >
                    <AnimatedCursorPreview preview={prev} size={38} />
                    <span className="text-[10px] text-zinc-400">{role}</span>
                  </div>
                );
              })}
            </div>
          </div>

          {/* Interactive Live Hover Pad */}
          <LiveHoverPad previews={previews} title="Test Recolored Cursor" compact />

          {/* Save Name */}
          <div className="space-y-1.5">
            <label className="text-xs font-medium text-zinc-300">Variant Name</label>
            <input
              type="text"
              value={newPackName}
              onChange={(e) => setNewPackName(e.target.value)}
              className="w-full rounded-lg border border-[#2c2c34] bg-[#111114] px-3 py-2 text-xs text-zinc-100 focus:border-zinc-400 focus:outline-none"
            />
          </div>
        </div>

        {/* Footer */}
        <div className="flex items-center justify-end gap-2 px-5 py-3.5 border-t border-[#242429] bg-[#131316]">
          <button
            type="button"
            disabled={saving}
            onClick={() => handleSave(false)}
            className="rounded-lg border border-[#2c2c34] bg-[#1e1e23] hover:bg-[#27272e] px-3.5 py-2 text-xs font-medium text-zinc-200 transition cursor-pointer disabled:opacity-50"
          >
            Save to Library
          </button>
          <button
            type="button"
            disabled={saving}
            onClick={() => handleSave(true)}
            className="inline-flex items-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white px-4 py-2 text-xs font-semibold text-[#09090b] transition cursor-pointer disabled:opacity-50"
          >
            {saving && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            Save &amp; Use Now
          </button>
        </div>
      </div>
    </div>
  );
};
