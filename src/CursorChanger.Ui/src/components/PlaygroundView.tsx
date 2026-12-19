import React, { useState } from 'react';
import {
  Ban,
  Crosshair,
  HelpCircle,
  Loader,
  MousePointer,
  MousePointerClick,
  Move,
  Type,
} from 'lucide-react';

export const PlaygroundView: React.FC = () => {
  const [sampleText, setSampleText] = useState(
    'Click and select text here to feel your active IBeam text cursor.'
  );
  const [clicks, setClicks] = useState(0);

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3.5">
        <div className="cursor-default rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <MousePointer className="w-3.5 h-3.5 text-zinc-400" /> Normal Select (Arrow)
          </div>
          <p className="text-[11px] text-zinc-500">Default Windows pointer surface.</p>
        </div>

        <button
          type="button"
          onClick={() => setClicks((c) => c + 1)}
          className="cursor-pointer text-left rounded-xl border border-[#2c2c34] bg-[#1b1b20] hover:bg-[#222228] p-4 flex flex-col gap-1.5 transition"
        >
          <div className="flex items-center justify-between">
            <span className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
              <MousePointerClick className="w-3.5 h-3.5 text-zinc-400" /> Hover / Link (Hand)
            </span>
            <span className="font-mono text-[10px] text-zinc-400">{clicks} clicks</span>
          </div>
          <p className="text-[11px] text-zinc-500">Test interactive link hover &amp; click feel.</p>
        </button>

        <div className="cursor-text rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-2">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Type className="w-3.5 h-3.5 text-zinc-400" /> Text Select (IBeam)
          </div>
          <input
            type="text"
            value={sampleText}
            onChange={(e) => setSampleText(e.target.value)}
            className="w-full rounded-lg border border-[#2d2d35] bg-[#101013] px-2.5 py-1.5 text-xs text-zinc-200 focus:border-zinc-400 focus:outline-none"
          />
        </div>

        <div className="cursor-wait rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Loader className="w-3.5 h-3.5 text-zinc-400 animate-spin" /> Busy (Wait .ani)
          </div>
          <p className="text-[11px] text-zinc-500">Triggers your animated Busy cursor.</p>
        </div>

        <div className="cursor-progress rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Loader className="w-3.5 h-3.5 text-zinc-400" /> Working (AppStarting .ani)
          </div>
          <p className="text-[11px] text-zinc-500">Triggers pointer + background spinner.</p>
        </div>

        <div className="cursor-crosshair checker-dark rounded-xl border border-[#27272b] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Crosshair className="w-3.5 h-3.5 text-zinc-400" /> Precision Crosshair
          </div>
          <p className="text-[11px] text-zinc-500">Test pixel-accurate selection aiming.</p>
        </div>

        <div className="cursor-move rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Move className="w-3.5 h-3.5 text-zinc-400" /> Move (SizeAll)
          </div>
          <p className="text-[11px] text-zinc-500">Triggers 4-way move cursor.</p>
        </div>

        <div className="cursor-not-allowed rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <Ban className="w-3.5 h-3.5 text-zinc-400" /> Unavailable (No)
          </div>
          <p className="text-[11px] text-zinc-500">Triggers disabled/forbidden indicator.</p>
        </div>

        <div className="cursor-help rounded-xl border border-[#27272b] bg-[#161619] p-4 flex flex-col gap-1.5 hover:border-[#373740]">
          <div className="flex items-center gap-2 text-zinc-100 font-medium text-xs">
            <HelpCircle className="w-3.5 h-3.5 text-zinc-400" /> Help Select
          </div>
          <p className="text-[11px] text-zinc-500">Triggers contextual help pointer.</p>
        </div>
      </div>

      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
        <div className="cursor-ns-resize rounded-xl border border-[#27272b] bg-[#161619] p-3.5 text-center text-xs text-zinc-300 hover:border-[#3a3a44]">
          ↕ Vertical Resize (N-S)
        </div>
        <div className="cursor-ew-resize rounded-xl border border-[#27272b] bg-[#161619] p-3.5 text-center text-xs text-zinc-300 hover:border-[#3a3a44]">
          ↔ Horizontal Resize (W-E)
        </div>
        <div className="cursor-nwse-resize rounded-xl border border-[#27272b] bg-[#161619] p-3.5 text-center text-xs text-zinc-300 hover:border-[#3a3a44]">
          ↖↘ Diagonal 1 (NW-SE)
        </div>
        <div className="cursor-nesw-resize rounded-xl border border-[#27272b] bg-[#161619] p-3.5 text-center text-xs text-zinc-300 hover:border-[#3a3a44]">
          ↗↙ Diagonal 2 (NE-SW)
        </div>
      </div>
    </div>
  );
};
