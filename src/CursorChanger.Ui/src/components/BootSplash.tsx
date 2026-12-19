import React from 'react';

interface Props {
  fadingOut: boolean;
}

export const BootSplash: React.FC<Props> = ({ fadingOut }) => {
  return (
    <div
      className={`fixed inset-0 z-50 flex flex-col items-center justify-center bg-[#0f0f11] transition-opacity duration-300 ${
        fadingOut ? 'opacity-0 pointer-events-none' : 'opacity-100'
      }`}
    >
      <div className="flex flex-col items-center gap-5">
        {/* Animated Studio Cursor Emblem */}
        <div className="w-16 h-16 rounded-2xl border border-[#2c2c34] bg-[#161619] flex items-center justify-center shadow-2xl">
          <svg
            viewBox="0 0 36 36"
            className="w-9 h-9"
            fill="#f4f4f5"
            stroke="#f4f4f5"
            strokeWidth="2"
            strokeLinejoin="round"
          >
            <path
              className="boot-cursor-path"
              d="M9 6 L9 28 L15 22 L19.5 30 L22.5 28.5 L18 20.5 L26.5 20 Z"
            />
          </svg>
        </div>

        <div className="text-center space-y-1">
          <div className="text-base font-semibold tracking-tight text-zinc-100">
            CursorFlow
          </div>
          <div className="text-[11px] font-mono text-zinc-500">
            Initializing cursor engine &amp; library...
          </div>
        </div>

        {/* Minimalist indeterminate progress bar */}
        <div className="w-44 h-1 rounded-full bg-[#222228] overflow-hidden">
          <div className="boot-bar-runner h-full w-16 rounded-full bg-zinc-200" />
        </div>
      </div>
    </div>
  );
};
