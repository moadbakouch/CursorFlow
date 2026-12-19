import React from 'react';
import { Check, ExternalLink, Palette, Pencil, RotateCcw, Upload, X } from 'lucide-react';
import type {
  CursorPack,
  CursorPreviewData,
  CursorRole,
  CursorRoleMetadata,
} from '../types';
import { AnimatedCursorPreview } from './AnimatedCursorPreview';
import { LiveHoverPad } from './LiveHoverPad';

interface Props {
  pack: CursorPack;
  previews: CursorPreviewData[];
  roles: CursorRoleMetadata[];
  isActive: boolean;
  onClose: () => void;
  onApply: (packId: string) => void;
  onOpenRecolor: (packId: string) => void;
  onEditRolePixels: (packId: string, role: CursorRole) => void;
  onPickRoleOverride: (packId: string, role: CursorRole) => void;
  onClearRoleOverride: (packId: string, role: CursorRole) => void;
  onOpenExternalUrl: (url: string) => void;
}

export const PackInspectorModal: React.FC<Props> = ({
  pack,
  previews,
  roles,
  isActive,
  onClose,
  onApply,
  onOpenRecolor,
  onEditRolePixels,
  onPickRoleOverride,
  onClearRoleOverride,
  onOpenExternalUrl,
}) => {
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4">
      <div className="flex flex-col w-full max-w-4xl max-h-[90vh] rounded-xl border border-[#2a2a30] bg-[#161619] shadow-2xl overflow-hidden">
        {/* Header */}
        <div className="flex items-center justify-between gap-4 border-b border-[#242429] px-5 py-4">
          <div className="min-w-0">
            <div className="flex items-center gap-2">
              <h2 className="text-base font-semibold text-zinc-100 truncate">{pack.name}</h2>
              <span className="text-xs text-zinc-500">by {pack.author}</span>
            </div>
            <p className="text-[11px] text-zinc-500 mt-0.5 line-clamp-1">{pack.description}</p>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            {pack.sourceUrl && (
              <button
                type="button"
                onClick={() => onOpenExternalUrl(pack.sourceUrl!)}
                className="inline-flex items-center gap-1.5 rounded-lg border border-[#2b2b32] bg-[#1e1e23] hover:bg-[#27272e] px-3 py-1.5 text-xs font-medium text-zinc-300 transition cursor-pointer"
              >
                <ExternalLink className="w-3.5 h-3.5" /> Source
              </button>
            )}
            <button
              type="button"
              onClick={() => {
                onClose();
                onOpenRecolor(pack.id);
              }}
              className="inline-flex items-center gap-1.5 rounded-lg border border-[#2b2b32] bg-[#1e1e23] hover:bg-[#27272e] px-3 py-1.5 text-xs font-medium text-zinc-200 transition cursor-pointer"
            >
              <Palette className="w-3.5 h-3.5" /> Recolor
            </button>
            <button
              type="button"
              onClick={() => onApply(pack.id)}
              className={`inline-flex items-center gap-1.5 rounded-lg px-3.5 py-1.5 text-xs font-semibold transition cursor-pointer ${
                isActive
                  ? 'bg-[#25252c] text-zinc-100 border border-[#3a3a44]'
                  : 'bg-[#f4f4f5] hover:bg-white text-[#09090b]'
              }`}
            >
              {isActive ? (
                <>
                  <Check className="w-3.5 h-3.5 text-emerald-400" /> Active
                </>
              ) : (
                'Use All 17 Variations'
              )}
            </button>
            <button
              type="button"
              onClick={onClose}
              className="p-1.5 rounded-lg text-zinc-500 hover:text-zinc-200 hover:bg-[#232329] transition cursor-pointer"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        {/* Body */}
        <div className="flex-1 overflow-y-auto p-5 space-y-5">
          <LiveHoverPad previews={previews} title={`Preview "${pack.name}"`} compact />

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
            {roles.map((meta) => {
              const prev = previews.find((p) => p.role === meta.role);
              const hasOverride = Boolean(pack.customOverrides?.[meta.role]);

              return (
                <div
                  key={meta.role}
                  className={`flex items-center gap-3 rounded-lg border p-3 ${
                    hasOverride
                      ? 'border-zinc-500/60 bg-[#1d1d22]'
                      : 'border-[#25252b] bg-[#121215]'
                  }`}
                >
                  <div className="checker-dark shrink-0 w-12 h-12 rounded-lg border border-[#26262c] flex items-center justify-center">
                    <AnimatedCursorPreview
                      preview={prev}
                      size={36}
                      showHotspot
                      fallbackLabel="Aero"
                    />
                  </div>

                  <div className="min-w-0 flex-1">
                    <div className="flex items-center gap-1.5">
                      <span className="text-xs font-medium text-zinc-100 truncate">
                        {meta.displayName}
                      </span>
                      {prev?.isAnimated && (
                        <span className="rounded bg-[#26262e] px-1.5 py-0.5 text-[9px] font-mono text-zinc-300">
                          ANI
                        </span>
                      )}
                    </div>
                    <p className="text-[10px] text-zinc-500 truncate mt-0.5 font-mono">
                      {prev
                        ? `${prev.fileName} (${prev.hotspotX},${prev.hotspotY})`
                        : 'Windows Aero fallback'}
                    </p>

                    <div className="flex items-center gap-1.5 mt-2 flex-wrap">
                      <button
                        type="button"
                        onClick={() => onPickRoleOverride(pack.id, meta.role)}
                        className="inline-flex items-center gap-1 rounded-md bg-[#222228] hover:bg-[#2c2c34] px-2 py-1 text-[10px] font-medium text-zinc-200 transition cursor-pointer"
                      >
                        <Upload className="w-2.5 h-2.5" /> Swap
                      </button>
                      {prev && !prev.isAnimated && (
                        <button
                          type="button"
                          onClick={() => {
                            onClose();
                            onEditRolePixels(pack.id, meta.role);
                          }}
                          title="Edit this .cur in the 32×32 Pixel & Hotspot Editor"
                          className="inline-flex items-center gap-1 rounded-md bg-[#222228] hover:bg-[#2c2c34] px-2 py-1 text-[10px] font-medium text-zinc-200 transition cursor-pointer"
                        >
                          <Pencil className="w-2.5 h-2.5" /> Edit Pixels
                        </button>
                      )}
                      {hasOverride && (
                        <button
                          type="button"
                          onClick={() => onClearRoleOverride(pack.id, meta.role)}
                          className="inline-flex items-center gap-1 rounded-md bg-[#2c2c34] hover:bg-[#383842] px-2 py-1 text-[10px] font-medium text-zinc-300 transition cursor-pointer"
                        >
                          <RotateCcw className="w-2.5 h-2.5" /> Reset
                        </button>
                      )}
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </div>
  );
};
