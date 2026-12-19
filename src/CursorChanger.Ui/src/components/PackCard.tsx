import React from 'react';
import { Check, Palette, SlidersHorizontal, Star, Trash2 } from 'lucide-react';
import type { CursorRole, PackDto } from '../types';
import { AnimatedCursorPreview } from './AnimatedCursorPreview';

interface Props {
  dto: PackDto;
  isActive: boolean;
  isApplying: boolean;
  lightBackdrop: boolean;
  onApply: (packId: string) => void;
  onInspect: (packId: string) => void;
  onRecolor: (packId: string) => void;
  onToggleFavorite: (packId: string) => void;
  onDelete: (packId: string) => void;
}

const PRIMARY_SLOTS: { role: CursorRole; label: string }[] = [
  { role: 'Arrow', label: 'Normal' },
  { role: 'Hand', label: 'Hover' },
  { role: 'IBeam', label: 'Text' },
  { role: 'Wait', label: 'Busy' },
];

function safeCssCursor(prev: { width: number; height: number; hotspotX: number; hotspotY: number; frames: { dataUrl: string }[] } | undefined, fallback: string): string {
  if (!prev || !prev.frames[0]?.dataUrl || prev.width > 128 || prev.height > 128) return fallback;
  const hx = Math.max(0, Math.min(prev.width - 1, prev.hotspotX));
  const hy = Math.max(0, Math.min(prev.height - 1, prev.hotspotY));
  return `url("${prev.frames[0].dataUrl}") ${hx} ${hy}, ${fallback}`;
}

export const PackCard: React.FC<Props> = ({
  dto,
  isActive,
  isApplying,
  lightBackdrop,
  onApply,
  onInspect,
  onRecolor,
  onToggleFavorite,
  onDelete,
}) => {
  const { pack, previews, mappedRoleCount } = dto;
  const arrowPrev = previews.find((p) => p.role === 'Arrow');
  const hoverCss = safeCssCursor(arrowPrev, 'pointer');

  return (
    <div
      className={`group flex flex-col rounded-xl border transition-colors ${
        isActive
          ? 'border-zinc-300/70 bg-[#1c1c21]'
          : 'border-[#27272b] bg-[#161619] hover:border-[#383840]'
      }`}
    >
      <div className="p-4 flex flex-col flex-1 gap-3">
        {/* Header */}
        <div className="flex items-start justify-between gap-2">
          <div className="min-w-0">
            <div className="flex items-center gap-2">
              {isActive && (
                <span
                  className="w-2 h-2 rounded-full bg-emerald-500 shrink-0"
                  title="Currently active on Windows"
                />
              )}
              <h3 className="font-semibold text-zinc-100 truncate text-sm">
                {pack.name}
              </h3>
            </div>
            <p className="text-[11px] text-zinc-500 truncate mt-0.5">
              {pack.author} · {mappedRoleCount}/17 roles{pack.hasAnimatedCursors ? ' · Animated' : ''}
            </p>
          </div>

          <div className="flex items-center gap-0.5 shrink-0">
            <button
              type="button"
              onClick={() => onToggleFavorite(pack.id)}
              title={pack.isFavorite ? 'Unpin favorite' : 'Pin to Favorites & System Tray'}
              className={`p-1.5 rounded-lg transition cursor-pointer ${
                pack.isFavorite
                  ? 'text-amber-400'
                  : 'text-zinc-600 hover:text-zinc-300 hover:bg-[#232329]'
              }`}
            >
              <Star className="w-3.5 h-3.5" fill={pack.isFavorite ? 'currentColor' : 'none'} />
            </button>
            {!pack.isBuiltIn && (
              <button
                type="button"
                onClick={() => onDelete(pack.id)}
                title="Delete Pack"
                className="p-1.5 rounded-lg text-zinc-600 hover:text-rose-400 hover:bg-rose-500/10 transition cursor-pointer opacity-0 group-hover:opacity-100"
              >
                <Trash2 className="w-3.5 h-3.5" />
              </button>
            )}
          </div>
        </div>

        {/* Live 4-Variation Preview Stage (hovering previews the actual cursor!) */}
        <div
          onClick={() => onInspect(pack.id)}
          style={{ cursor: hoverCss }}
          title="Hover to preview pointer · Click to inspect all 17 roles"
          className={`${
            lightBackdrop ? 'checker-light' : 'checker-dark'
          } rounded-lg border border-[#26262c] p-2.5 grid grid-cols-4 gap-1.5`}
        >
          {PRIMARY_SLOTS.map((slot) => {
            const prev = previews.find((p) => p.role === slot.role);
            const slotCss = safeCssCursor(prev, hoverCss);
            return (
              <div
                key={slot.role}
                style={{ cursor: slotCss }}
                className={`flex flex-col items-center justify-center gap-1 py-1.5 rounded-md ${
                  lightBackdrop ? 'bg-white/45' : 'bg-[#111114]/65'
                }`}
              >
                <AnimatedCursorPreview preview={prev} size={32} fallbackLabel="Win" />
                <span
                  className={`text-[10px] font-medium ${
                    lightBackdrop ? 'text-zinc-700' : 'text-zinc-400'
                  }`}
                >
                  {slot.label}
                </span>
              </div>
            );
          })}
        </div>

        {/* Action Row */}
        <div className="mt-auto pt-1 flex items-center gap-1.5">
          <button
            type="button"
            disabled={isApplying}
            onClick={() => onApply(pack.id)}
            className={`flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg px-3 py-2 text-xs font-semibold transition cursor-pointer ${
              isActive
                ? 'bg-[#25252b] text-zinc-100 border border-[#3a3a44] hover:bg-[#2d2d35]'
                : 'bg-[#f4f4f5] hover:bg-white text-[#09090b]'
            } disabled:opacity-50`}
          >
            {isActive ? (
              <>
                <Check className="w-3.5 h-3.5 text-emerald-400" /> Active
              </>
            ) : (
              'Use Cursor'
            )}
          </button>

          <button
            type="button"
            onClick={() => onRecolor(pack.id)}
            title="Recolor this cursor pack"
            className="inline-flex items-center justify-center rounded-lg border border-[#2b2b31] bg-[#1e1e23] hover:bg-[#28282f] p-2 text-zinc-300 transition cursor-pointer"
          >
            <Palette className="w-3.5 h-3.5" />
          </button>

          <button
            type="button"
            onClick={() => onInspect(pack.id)}
            title="Inspect & customize all 17 roles"
            className="inline-flex items-center justify-center rounded-lg border border-[#2b2b31] bg-[#1e1e23] hover:bg-[#28282f] p-2 text-zinc-300 transition cursor-pointer"
          >
            <SlidersHorizontal className="w-3.5 h-3.5" />
          </button>
        </div>
      </div>
    </div>
  );
};
