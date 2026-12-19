import React, { useEffect, useState } from 'react';
import type { CursorPreviewData } from '../types';

interface Props {
  preview?: CursorPreviewData;
  size?: number;
  showHotspot?: boolean;
  fallbackLabel?: string;
}

export const AnimatedCursorPreview: React.FC<Props> = ({
  preview,
  size = 36,
  showHotspot = false,
  fallbackLabel = 'Default',
}) => {
  const [frameIdx, setFrameIdx] = useState(0);

  useEffect(() => {
    setFrameIdx(0);
    if (!preview || preview.frames.length <= 1) return;

    let cancelled = false;
    let timerId: number;

    const scheduleNext = (currentIdx: number) => {
      const dur = Math.max(20, preview.frames[currentIdx]?.durationMs ?? 80);
      timerId = window.setTimeout(() => {
        if (cancelled) return;
        const nextIdx = (currentIdx + 1) % preview.frames.length;
        setFrameIdx(nextIdx);
        scheduleNext(nextIdx);
      }, dur);
    };

    scheduleNext(0);
    return () => {
      cancelled = true;
      window.clearTimeout(timerId);
    };
  }, [preview]);

  if (!preview || preview.frames.length === 0) {
    return (
      <div
        style={{ width: size, height: size }}
        className="flex items-center justify-center rounded-lg border border-dashed border-slate-700/70 text-[10px] text-slate-500"
        title="Falls back to Windows Aero Default"
      >
        {fallbackLabel}
      </div>
    );
  }

  const currentFrame = preview.frames[frameIdx] ?? preview.frames[0];
  const hotLeftPct = preview.width > 0 ? (preview.hotspotX / preview.width) * 100 : 0;
  const hotTopPct = preview.height > 0 ? (preview.hotspotY / preview.height) * 100 : 0;

  return (
    <div
      style={{ width: size, height: size }}
      className="relative flex items-center justify-center select-none"
    >
      <img
        src={currentFrame.dataUrl}
        alt={preview.fileName}
        draggable={false}
        className="w-full h-full object-contain drop-shadow-[0_2px_6px_rgba(0,0,0,0.65)]"
        style={{ imageRendering: preview.width <= 32 ? 'auto' : 'auto' }}
      />
      {showHotspot && (
        <span
          style={{ left: `${hotLeftPct}%`, top: `${hotTopPct}%` }}
          className="pointer-events-none absolute w-1.5 h-1.5 -translate-x-1/2 -translate-y-1/2 rounded-full bg-rose-500 ring-2 ring-white/80"
          title={`Hotspot (${preview.hotspotX}, ${preview.hotspotY})`}
        />
      )}
    </div>
  );
};
