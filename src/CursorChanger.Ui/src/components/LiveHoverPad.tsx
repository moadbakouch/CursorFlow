import React, { useState } from 'react';
import { Moon, Sun } from 'lucide-react';
import type { CursorPreviewData, CursorRole } from '../types';

interface Props {
  previews: CursorPreviewData[];
  title?: string;
  compact?: boolean;
}

function buildCssCursor(preview?: CursorPreviewData, fallback = 'default'): string {
  if (!preview || !preview.frames[0]?.dataUrl) return fallback;
  const hx = Math.max(0, Math.min(preview.width - 1, preview.hotspotX));
  const hy = Math.max(0, Math.min(preview.height - 1, preview.hotspotY));
  return `url("${preview.frames[0].dataUrl}") ${hx} ${hy}, ${fallback}`;
}

export const LiveHoverPad: React.FC<Props> = ({
  previews,
  title = 'Live Hover Preview',
  compact = false,
}) => {
  const [lightBg, setLightBg] = useState(false);

  const byRole = (r: CursorRole) => previews.find((p) => p.role === r);
  const arrowCss = buildCssCursor(byRole('Arrow'), 'default');
  const handCss = buildCssCursor(byRole('Hand'), 'pointer');
  const textCss = buildCssCursor(byRole('IBeam'), 'text');
  const waitCss = buildCssCursor(byRole('Wait'), 'wait');
  const crossCss = buildCssCursor(byRole('Crosshair'), 'crosshair');

  return (
    <div className="rounded-xl border border-[#27272b] bg-[#141417] overflow-hidden">
      <div className="flex items-center justify-between px-3 py-2 border-b border-[#242428] bg-[#18181c]">
        <span className="text-[11px] font-medium text-zinc-400">
          {title} — <span className="text-zinc-500">move mouse here to test before applying</span>
        </span>
        <button
          type="button"
          onClick={() => setLightBg((v) => !v)}
          title="Toggle light/dark preview backdrop"
          className="inline-flex items-center gap-1 rounded-md border border-[#2d2d33] bg-[#202025] hover:bg-[#2a2a30] px-2 py-0.5 text-[10px] text-zinc-300 transition cursor-pointer"
        >
          {lightBg ? <Moon className="w-3 h-3" /> : <Sun className="w-3 h-3" />}
          {lightBg ? 'Dark' : 'Light'}
        </button>
      </div>

      <div
        style={{ cursor: arrowCss }}
        className={`${lightBg ? 'checker-light text-zinc-900' : 'checker-dark text-zinc-200'} ${
          compact ? 'p-3' : 'p-4'
        } flex flex-wrap items-center gap-2.5`}
      >
        <div
          style={{ cursor: arrowCss }}
          className={`rounded-lg border px-3 py-2 text-xs font-medium ${
            lightBg
              ? 'border-zinc-400/60 bg-white/75 text-zinc-800'
              : 'border-[#2f2f36] bg-[#16161a]/85 text-zinc-300'
          }`}
        >
          Normal Area
        </div>

        <button
          type="button"
          style={{ cursor: handCss }}
          className={`rounded-lg border px-3 py-2 text-xs font-semibold transition ${
            lightBg
              ? 'border-zinc-900 bg-zinc-900 text-white hover:bg-zinc-800'
              : 'border-zinc-200 bg-zinc-100 text-zinc-950 hover:bg-white'
          }`}
        >
          Hover / Link
        </button>

        <input
          type="text"
          readOnly
          value="Text select (I-Beam)"
          style={{ cursor: textCss }}
          className={`w-40 rounded-lg border px-2.5 py-2 text-xs focus:outline-none ${
            lightBg
              ? 'border-zinc-400 bg-white/90 text-zinc-900'
              : 'border-[#32323a] bg-[#0f0f12] text-zinc-200'
          }`}
        />

        {!compact && (
          <>
            <div
              style={{ cursor: waitCss }}
              className={`rounded-lg border px-3 py-2 text-xs ${
                lightBg
                  ? 'border-zinc-400/60 bg-white/75 text-zinc-700'
                  : 'border-[#2f2f36] bg-[#16161a]/85 text-zinc-400'
              }`}
            >
              Busy
            </div>
            <div
              style={{ cursor: crossCss }}
              className={`rounded-lg border px-3 py-2 text-xs ${
                lightBg
                  ? 'border-zinc-400/60 bg-white/75 text-zinc-700'
                  : 'border-[#2f2f36] bg-[#16161a]/85 text-zinc-400'
              }`}
            >
              Crosshair
            </div>
          </>
        )}
      </div>
    </div>
  );
};
