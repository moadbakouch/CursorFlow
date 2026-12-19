import React, { useEffect, useState } from 'react';
import { FolderOpen, History, Minimize2, RotateCcw } from 'lucide-react';
import type { AppWindowSettings, CursorPreviewData, SystemCursorState } from '../types';
import { AnimatedCursorPreview } from './AnimatedCursorPreview';

interface Props {
  state: SystemCursorState;
  appSettings: AppWindowSettings;
  activeArrowPreview?: CursorPreviewData;
  dataDir: string;
  onSetCursorSize: (size: number) => Promise<void>;
  onUpdateAppSettings: (next: AppWindowSettings) => Promise<void>;
  onMinimizeToTray: () => void;
  onResetDefault: () => Promise<void>;
  onRestoreOriginal: () => Promise<void>;
  onOpenPacksFolder: () => void;
}

export const SettingsView: React.FC<Props> = ({
  state,
  appSettings,
  activeArrowPreview,
  dataDir,
  onSetCursorSize,
  onUpdateAppSettings,
  onMinimizeToTray,
  onResetDefault,
  onRestoreOriginal,
  onOpenPacksFolder,
}) => {
  const [sizeVal, setSizeVal] = useState<number>(Math.max(16, state.cursorBaseSize || 32));

  useEffect(() => {
    setSizeVal(Math.max(16, state.cursorBaseSize || 32));
  }, [state.cursorBaseSize]);

  const commitSize = async (next: number) => {
    const clamped = Math.max(16, Math.min(128, next));
    setSizeVal(clamped);
    await onSetCursorSize(clamped);
  };

  return (
    <div className="max-w-3xl flex flex-col gap-4">
      {/* Continuous Size Slider with Live Visual Preview */}
      <div className="rounded-xl border border-[#27272b] bg-[#161619] p-5 space-y-4">
        <div className="flex items-center justify-between gap-4">
          <div>
            <h3 className="text-sm font-semibold text-zinc-100">System Cursor Size</h3>
            <p className="text-xs text-zinc-500 mt-0.5">
              Drag the slider to scale your Windows cursor live from 16px to 128px.
            </p>
          </div>
          <span className="rounded-lg border border-[#2c2c34] bg-[#101013] px-2.5 py-1 font-mono text-xs text-zinc-200">
            {sizeVal}px
          </span>
        </div>

        <div className="flex items-center gap-5">
          <div className="flex-1 space-y-2.5">
            <input
              type="range"
              min={16}
              max={128}
              step={2}
              value={sizeVal}
              onChange={(e) => {
                const v = Number(e.target.value);
                setSizeVal(v);
                commitSize(v);
              }}
              className="studio-slider w-full"
            />
            <div className="flex justify-between text-[10px] font-mono text-zinc-500">
              <button
                type="button"
                onClick={() => commitSize(16)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                16px
              </button>
              <button
                type="button"
                onClick={() => commitSize(24)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                24px
              </button>
              <button
                type="button"
                onClick={() => commitSize(32)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                32px
              </button>
              <button
                type="button"
                onClick={() => commitSize(48)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                48px
              </button>
              <button
                type="button"
                onClick={() => commitSize(64)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                64px
              </button>
              <button
                type="button"
                onClick={() => commitSize(96)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                96px
              </button>
              <button
                type="button"
                onClick={() => commitSize(128)}
                className="hover:text-zinc-200 cursor-pointer"
              >
                128px
              </button>
            </div>
          </div>

          <div className="checker-dark w-28 h-28 rounded-xl border border-[#28282f] flex items-center justify-center shrink-0 overflow-hidden">
            <AnimatedCursorPreview
              preview={activeArrowPreview}
              size={Math.min(96, Math.max(20, Math.round(sizeVal * 0.78)))}
              fallbackLabel={`${sizeVal}px`}
            />
          </div>
        </div>
      </div>

      {/* Windows Tray & Minimize Behavior */}
      <div className="rounded-xl border border-[#27272b] bg-[#161619] p-5 space-y-4">
        <div className="flex items-center justify-between gap-4">
          <div>
            <h3 className="text-sm font-semibold text-zinc-100">
              Windows System Tray &amp; Minimize
            </h3>
            <p className="text-xs text-zinc-500 mt-0.5">
              Keep CursorFlow tucked in the Windows tray for instant right-click cursor switching.
            </p>
          </div>
          <button
            type="button"
            onClick={onMinimizeToTray}
            className="shrink-0 inline-flex items-center gap-1.5 rounded-lg border border-[#2d2d35] bg-[#1e1e23] hover:bg-[#27272e] px-3 py-1.5 text-xs font-medium text-zinc-200 transition cursor-pointer"
          >
            <Minimize2 className="w-3.5 h-3.5 text-zinc-400" /> Minimize to Tray Now
          </button>
        </div>

        <div className="space-y-2.5 pt-1">
          <label className="flex items-center justify-between rounded-lg border border-[#25252b] bg-[#121215] px-3.5 py-2.5 cursor-pointer">
            <div>
              <div className="text-xs font-medium text-zinc-200">
                Minimize to Windows System Tray
              </div>
              <div className="text-[11px] text-zinc-500">
                Clicking the window minimize button hides CursorFlow into the notification tray.
              </div>
            </div>
            <input
              type="checkbox"
              checked={appSettings.minimizeToTray}
              onChange={(e) =>
                onUpdateAppSettings({
                  ...appSettings,
                  minimizeToTray: e.target.checked,
                })
              }
              className="w-4 h-4 accent-zinc-200 cursor-pointer"
            />
          </label>

          <label className="flex items-center justify-between rounded-lg border border-[#25252b] bg-[#121215] px-3.5 py-2.5 cursor-pointer">
            <div>
              <div className="text-xs font-medium text-zinc-200">
                Keep running in Tray when closing window
              </div>
              <div className="text-[11px] text-zinc-500">
                Clicking X hides to tray instead of exiting (use Quit in tray menu to exit).
              </div>
            </div>
            <input
              type="checkbox"
              checked={appSettings.closeToTray}
              onChange={(e) =>
                onUpdateAppSettings({
                  ...appSettings,
                  closeToTray: e.target.checked,
                })
              }
              className="w-4 h-4 accent-zinc-200 cursor-pointer"
            />
          </label>
        </div>
      </div>

      {/* Recovery & Backup */}
      <div className="rounded-xl border border-[#27272b] bg-[#161619] p-5 space-y-3.5">
        <div>
          <h3 className="text-sm font-semibold text-zinc-100">Backup &amp; Restore</h3>
          <p className="text-xs text-zinc-500 mt-0.5">
            Your pre-app Windows cursor registry configuration is backed up locally.
          </p>
        </div>

        <div className="flex flex-wrap gap-2.5">
          <button
            type="button"
            onClick={onResetDefault}
            className="inline-flex items-center gap-2 rounded-lg border border-[#2d2d35] bg-[#1e1e23] hover:bg-[#27272e] px-3.5 py-2 text-xs font-medium text-zinc-100 transition cursor-pointer"
          >
            <RotateCcw className="w-3.5 h-3.5 text-zinc-400" />
            Reset to Windows Default (Aero)
          </button>

          {state.hasOriginalBackup && (
            <button
              type="button"
              onClick={onRestoreOriginal}
              className="inline-flex items-center gap-2 rounded-lg border border-[#2d2d35] bg-[#1e1e23] hover:bg-[#27272e] px-3.5 py-2 text-xs font-medium text-zinc-100 transition cursor-pointer"
            >
              <History className="w-3.5 h-3.5 text-zinc-400" />
              Restore Pre-App Original Cursors
            </button>
          )}
        </div>
      </div>

      {/* Local Storage */}
      <div className="rounded-xl border border-[#27272b] bg-[#161619] p-5 flex items-center justify-between gap-4">
        <div className="min-w-0">
          <h3 className="text-sm font-semibold text-zinc-100">Pack Storage Location</h3>
          <p className="text-xs text-zinc-500 mt-0.5 truncate font-mono">{dataDir}</p>
        </div>
        <button
          type="button"
          onClick={onOpenPacksFolder}
          className="shrink-0 inline-flex items-center gap-1.5 rounded-lg border border-[#2d2d35] bg-[#1e1e23] hover:bg-[#27272e] px-3.5 py-2 text-xs font-medium text-zinc-200 transition cursor-pointer"
        >
          <FolderOpen className="w-3.5 h-3.5 text-zinc-400" /> Open Folder
        </button>
      </div>
    </div>
  );
};
