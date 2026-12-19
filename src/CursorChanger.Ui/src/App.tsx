import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  CheckCircle2,
  FolderPlus,
  Gamepad2,
  Grid,
  Loader2,
  Minimize2,
  Moon,
  MousePointer2,
  PenTool,
  RotateCcw,
  Search,
  Settings,
  ShoppingBag,
  Sun,
  Upload,
  X,
} from 'lucide-react';
import { bridge } from './api/bridge';
import { BootSplash } from './components/BootSplash';
import { FeedbackWidget } from './components/FeedbackWidget';
import { PackCard } from './components/PackCard';
import { PackInspectorModal } from './components/PackInspectorModal';
import { PlaygroundView } from './components/PlaygroundView';
import { RecolorModal } from './components/RecolorModal';
import { SettingsView } from './components/SettingsView';
import { StoreView } from './components/StoreView';
import { StudioView } from './components/StudioView';
import type {
  AppInitPayload,
  AppWindowSettings,
  CursorPack,
  CursorPreviewData,
  CursorRole,
  CursorRoleMetadata,
  PackDto,
  StoreInstallProgress,
  StoreListing,
  StoreProviderInfo,
  SystemCursorState,
} from './types';

type NavTab = 'library' | 'studio' | 'store' | 'playground' | 'settings';
type LibraryFilter = 'all' | 'favorites' | 'custom' | 'animated';

interface ToastMsg {
  id: number;
  kind: 'success' | 'error' | 'info';
  message: string;
}

export const App: React.FC = () => {
  const [tab, setTab] = useState<NavTab>('library');
  const [booting, setBooting] = useState<boolean>(true);
  const [splashFading, setSplashFading] = useState<boolean>(false);
  const [showSplash, setShowSplash] = useState<boolean>(true);
  const [pixelEditRequest, setPixelEditRequest] = useState<{
    packId: string;
    role: CursorRole;
  } | null>(null);
  const [roles, setRoles] = useState<CursorRoleMetadata[]>([]);
  const [packs, setPacks] = useState<PackDto[]>([]);
  const [providers, setProviders] = useState<StoreProviderInfo[]>([]);
  const [dataDir, setDataDir] = useState<string>('');
  const [sysState, setSysState] = useState<SystemCursorState>({
    activePackId: null,
    activeSchemeName: 'Windows Default',
    cursorBaseSize: 32,
    hasOriginalBackup: true,
    currentPaths: {},
  });

  const [sidebarSize, setSidebarSize] = useState<number>(32);
  const sizeTimerRef = useRef<number | null>(null);
  const [appSettings, setAppSettings] = useState<AppWindowSettings>({
    minimizeToTray: true,
    closeToTray: false,
  });
  const [lightBackdrop, setLightBackdrop] = useState<boolean>(false);
  const [libSearch, setLibSearch] = useState<string>('');
  const [libFilter, setLibFilter] = useState<LibraryFilter>('all');
  const [applyingId, setApplyingId] = useState<string | null>(null);

  const [inspected, setInspected] = useState<{
    pack: CursorPack;
    previews: CursorPreviewData[];
  } | null>(null);

  const [recoloringDto, setRecoloringDto] = useState<PackDto | null>(null);

  const [storeProgress, setStoreProgress] = useState<
    Record<string, StoreInstallProgress>
  >({});

  const [toasts, setToasts] = useState<ToastMsg[]>([]);

  const pushToast = (kind: ToastMsg['kind'], message: string) => {
    const id = Date.now() + Math.floor(Math.random() * 1000);
    setToasts((prev) => [...prev.slice(-3), { id, kind, message }]);
    window.setTimeout(() => {
      setToasts((prev) => prev.filter((t) => t.id !== id));
    }, 4000);
  };

  useEffect(() => {
    const init = async () => {
      const startedAt = Date.now();
      try {
        const data = await bridge.invoke<AppInitPayload>('app.init');
        setRoles(data.roles);
        setPacks(data.packs);
        setSysState(data.state);
        setSidebarSize(data.state.cursorBaseSize || 32);
        if (data.appSettings) setAppSettings(data.appSettings);
        setProviders(data.providers);
        setDataDir(data.dataDir);
      } catch (err: any) {
        pushToast('error', err?.message || 'Failed to initialize CursorFlow backend.');
      } finally {
        const elapsed = Date.now() - startedAt;
        const remain = Math.max(0, 820 - elapsed);
        window.setTimeout(() => {
          setBooting(false);
          setSplashFading(true);
          window.setTimeout(() => setShowSplash(false), 320);
        }, remain);
      }
    };

    init();

    const unsubProgress = bridge.on<StoreInstallProgress>('store.progress', (prog) => {
      setStoreProgress((prev) => ({ ...prev, [prog.listingId]: prog }));
    });

    const unsubState = bridge.on<SystemCursorState>('system.stateChanged', (nextState) => {
      setSysState(nextState);
      setSidebarSize(nextState.cursorBaseSize || 32);
    });

    const unsubImported = bridge.on<{ count: number; firstPackName: string }>(
      'library.imported',
      async (info) => {
        const list = await bridge.invoke<PackDto[]>('library.list');
        setPacks(list);
        pushToast('success', `Imported "${info.firstPackName}" into My Library.`);
      }
    );

    const unsubToast = bridge.on<{ kind: ToastMsg['kind']; message: string }>(
      'app.toast',
      (t) => pushToast(t.kind || 'info', t.message)
    );

    return () => {
      unsubProgress();
      unsubState();
      unsubImported();
      unsubToast();
    };
  }, []);

  const installedPackIds = useMemo(
    () => new Set(packs.map((p) => p.pack.id)),
    [packs]
  );

  const filteredPacks = useMemo(() => {
    return packs.filter((dto) => {
      const p = dto.pack;
      if (libFilter === 'favorites' && !p.isFavorite) return false;
      if (libFilter === 'custom' && p.isBuiltIn) return false;
      if (libFilter === 'animated' && !p.hasAnimatedCursors) return false;

      if (libSearch.trim()) {
        const q = libSearch.trim().toLowerCase();
        const match =
          p.name.toLowerCase().includes(q) ||
          p.author.toLowerCase().includes(q) ||
          p.sourceName.toLowerCase().includes(q) ||
          p.tags.some((t) => t.toLowerCase().includes(q));
        if (!match) return false;
      }

      return true;
    });
  }, [packs, libFilter, libSearch]);

  const activePackDto = useMemo(
    () => packs.find((p) => p.pack.id === sysState.activePackId),
    [packs, sysState.activePackId]
  );

  const activeArrowPreview = useMemo(
    () => activePackDto?.previews.find((pr) => pr.role === 'Arrow'),
    [activePackDto]
  );

  const activePackName = activePackDto?.pack.name || sysState.activeSchemeName || 'Windows Default';

  const handleApplyPack = async (packId: string) => {
    setApplyingId(packId);
    try {
      const nextState = await bridge.invoke<SystemCursorState>('library.applyPack', {
        packId,
      });
      setSysState(nextState);
      const target = packs.find((x) => x.pack.id === packId)?.pack.name ?? 'Cursor Pack';
      pushToast('success', `Activated "${target}" across all Windows cursor states.`);
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to apply cursor pack.');
    } finally {
      setApplyingId(null);
    }
  };

  const handleInspectPack = async (packId: string) => {
    try {
      const res = await bridge.invoke<{
        pack: CursorPack;
        previews: CursorPreviewData[];
      }>('library.inspectPack', { packId });
      setInspected(res);
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to inspect pack.');
    }
  };

  const handleOpenRecolor = (packId: string) => {
    const dto = packs.find((p) => p.pack.id === packId);
    if (dto) setRecoloringDto(dto);
  };

  const handleToggleFavorite = async (packId: string) => {
    try {
      const updatedDto = await bridge.invoke<PackDto>('library.toggleFavorite', {
        packId,
      });
      setPacks((prev) =>
        prev.map((item) => (item.pack.id === packId ? updatedDto : item))
      );
    } catch (err: any) {
      pushToast('error', err?.message || 'Could not update favorite.');
    }
  };

  const handleDeletePack = async (packId: string) => {
    try {
      const res = await bridge.invoke<{ packs: PackDto[]; state: SystemCursorState }>(
        'library.deletePack',
        { packId }
      );
      setPacks(res.packs);
      setSysState(res.state);
      pushToast('info', 'Removed pack from library.');
    } catch (err: any) {
      pushToast('error', err?.message || 'Could not delete pack.');
    }
  };

  const handleSetCursorSize = async (size: number) => {
    const clamped = Math.max(16, Math.min(128, size));
    setSidebarSize(clamped);
    if (sizeTimerRef.current) {
      window.clearTimeout(sizeTimerRef.current);
    }
    sizeTimerRef.current = window.setTimeout(async () => {
      try {
        const next = await bridge.invoke<SystemCursorState>('system.setCursorSize', {
          size: clamped,
        });
        setSysState(next);
      } catch (err: any) {
        pushToast('error', err?.message || 'Failed to update cursor size.');
      }
    }, 80);
  };

  const handleImportZip = async (applyImmediately: boolean) => {
    try {
      const res = await bridge.invoke<{
        cancelled?: boolean;
        packs?: PackDto[];
        state?: SystemCursorState;
      }>('library.pickAndImportZip', { applyImmediately });
      if (res.cancelled) return;
      if (res.packs) setPacks(res.packs);
      if (res.state) setSysState(res.state);
      pushToast(
        'success',
        applyImmediately ? 'Imported and applied cursor pack.' : 'Imported cursor pack.'
      );
    } catch (err: any) {
      pushToast('error', err?.message || 'Import failed.');
    }
  };

  const handleImportFolder = async () => {
    try {
      const res = await bridge.invoke<{
        cancelled?: boolean;
        packs?: PackDto[];
        state?: SystemCursorState;
      }>('library.pickAndImportFolder');
      if (res.cancelled) return;
      if (res.packs) setPacks(res.packs);
      if (res.state) setSysState(res.state);
      pushToast('success', 'Imported cursor folder into My Library.');
    } catch (err: any) {
      pushToast('error', err?.message || 'Folder import failed.');
    }
  };

  const handleInstallFromStore = async (
    listing: StoreListing,
    applyImmediately: boolean
  ) => {
    try {
      const res = await bridge.invoke<{
        importedIds: string[];
        packs: PackDto[];
        state: SystemCursorState;
      }>('store.install', { listing, applyImmediately });
      setPacks(res.packs);
      setSysState(res.state);
      pushToast(
        'success',
        applyImmediately
          ? `Downloaded & activated "${listing.name}".`
          : `Downloaded "${listing.name}" to My Library.`
      );
    } catch (err: any) {
      pushToast('error', err?.message || `Failed to install ${listing.name}.`);
    }
  };

  const handleResetDefault = async () => {
    try {
      const next = await bridge.invoke<SystemCursorState>('system.resetDefault');
      setSysState(next);
      pushToast('info', 'Restored default Windows Aero cursors.');
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to reset cursors.');
    }
  };

  const handleRestoreOriginal = async () => {
    try {
      const next = await bridge.invoke<SystemCursorState>('system.restoreOriginal');
      setSysState(next);
      setSidebarSize(next.cursorBaseSize || 32);
      pushToast('success', 'Restored your pre-app original cursor configuration.');
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to restore backup.');
    }
  };

  const handlePickRoleOverride = async (packId: string, role: CursorRole) => {
    try {
      const res = await bridge.invoke<{
        cancelled: boolean;
        pack: CursorPack;
        previews: CursorPreviewData[];
        packDto: PackDto;
        state: SystemCursorState;
      }>('library.pickRoleOverride', { packId, role });
      if (res.cancelled) return;
      setInspected({ pack: res.pack, previews: res.previews });
      setPacks((prev) =>
        prev.map((x) => (x.pack.id === packId ? res.packDto : x))
      );
      setSysState(res.state);
      pushToast('success', `Updated ${role} variation.`);
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to override cursor role.');
    }
  };

  const handleClearRoleOverride = async (packId: string, role: CursorRole) => {
    try {
      const res = await bridge.invoke<{
        pack: CursorPack;
        previews: CursorPreviewData[];
        packDto: PackDto;
        state: SystemCursorState;
      }>('library.clearRoleOverride', { packId, role });
      setInspected({ pack: res.pack, previews: res.previews });
      setPacks((prev) =>
        prev.map((x) => (x.pack.id === packId ? res.packDto : x))
      );
      setSysState(res.state);
      pushToast('info', `Reset ${role} variation to default.`);
    } catch (err: any) {
      pushToast('error', err?.message || 'Failed to reset role override.');
    }
  };

  const handleOpenExternalUrl = (url: string) => {
    bridge.invoke('system.openExternalUrl', { url }).catch(() => {});
  };

  if (booting) {
    return <BootSplash fadingOut={false} />;
  }

  return (
    <div className="h-screen w-screen flex bg-[#0f0f11] text-zinc-100 overflow-hidden">
      {showSplash && <BootSplash fadingOut={splashFading} />}
      {/* Minimalist Studio Sidebar */}
      <aside className="w-60 shrink-0 border-r border-[#232328] bg-[#141417] flex flex-col justify-between p-3.5">
        <div className="space-y-5">
          {/* Brand */}
          <div className="flex items-center gap-2.5 px-2 pt-1">
            <div className="w-8 h-8 rounded-lg bg-[#f4f4f5] flex items-center justify-center">
              <MousePointer2 className="w-4 h-4 text-[#09090b] fill-[#09090b]" />
            </div>
            <div>
              <div className="font-semibold text-sm tracking-tight text-zinc-100 leading-none">
                CursorFlow
              </div>
              <div className="text-[11px] text-zinc-500 mt-0.5">Studio &amp; Store</div>
            </div>
          </div>

          {/* Nav */}
          <nav className="space-y-0.5">
            {(
              [
                ['library', Grid, 'Library', String(packs.length)],
                ['studio', PenTool, 'Cursor Studio', 'New'],
                ['store', ShoppingBag, 'Cursor Store', null],
                ['playground', Gamepad2, 'Playground', null],
                ['settings', Settings, 'Settings', null],
              ] as const
            ).map(([id, Icon, label, badge]) => (
              <button
                key={id}
                type="button"
                onClick={() => setTab(id)}
                className={`w-full flex items-center justify-between rounded-lg px-3 py-2 text-xs font-medium transition cursor-pointer ${
                  tab === id
                    ? 'bg-[#24242b] text-white'
                    : 'text-zinc-400 hover:text-zinc-100 hover:bg-[#1c1c21]'
                }`}
              >
                <span className="flex items-center gap-2.5">
                  <Icon className="w-4 h-4" /> {label}
                </span>
                {badge && (
                  <span className="text-[10px] font-mono text-zinc-400 bg-[#1a1a1f] border border-[#2c2c34] rounded px-1.5 py-0.5">
                    {badge}
                  </span>
                )}
              </button>
            ))}
          </nav>
        </div>

        {/* Bottom Dock: Live Size Slider + Active Pack + Reset */}
        <div className="space-y-3 border-t border-[#232328] pt-3.5">
          {/* Quick Live Size Slider */}
          <div className="rounded-lg border border-[#25252b] bg-[#101013] p-3 space-y-2">
            <div className="flex items-center justify-between text-[11px]">
              <span className="text-zinc-400 font-medium">Cursor Size</span>
              <span className="font-mono text-zinc-200">{sidebarSize}px</span>
            </div>
            <input
              type="range"
              min={16}
              max={128}
              step={2}
              value={Math.max(16, sidebarSize)}
              onChange={(e) => handleSetCursorSize(Number(e.target.value))}
              className="studio-slider w-full"
            />
          </div>

          {/* Active Pack & Reset */}
          <div className="rounded-lg border border-[#25252b] bg-[#101013] p-3 space-y-2.5">
            <div>
              <div className="text-[10px] uppercase tracking-wider text-zinc-500">
                Active Scheme
              </div>
              <div className="text-xs font-medium text-zinc-100 truncate mt-0.5 flex items-center gap-1.5">
                <span className="w-1.5 h-1.5 rounded-full bg-emerald-500 shrink-0" />
                {activePackName}
              </div>
            </div>
            <div className="flex gap-1.5">
              <button
                type="button"
                onClick={handleResetDefault}
                className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-md border border-[#2c2c34] bg-[#1b1b20] hover:bg-[#25252c] px-2 py-1.5 text-[11px] font-medium text-zinc-300 transition cursor-pointer"
              >
                <RotateCcw className="w-3 h-3" /> Reset
              </button>
              <button
                type="button"
                onClick={() => bridge.invoke('window.minimizeToTray').catch(() => {})}
                title="Minimize to Windows System Tray"
                className="inline-flex items-center justify-center gap-1 rounded-md border border-[#2c2c34] bg-[#1b1b20] hover:bg-[#25252c] px-2.5 py-1.5 text-[11px] font-medium text-zinc-300 transition cursor-pointer"
              >
                <Minimize2 className="w-3 h-3" /> Tray
              </button>
            </div>
          </div>
        </div>
      </aside>

      {/* Main Content */}
      <main className="flex-1 flex flex-col min-w-0 overflow-hidden">
        {/* Clean Header */}
        <header className="shrink-0 border-b border-[#222227] bg-[#121215] px-6 py-3.5 flex items-center justify-between gap-4">
          <div>
            <h1 className="text-base font-semibold text-zinc-100">
              {tab === 'library' && 'Cursor Library'}
              {tab === 'studio' && 'Cursor Studio'}
              {tab === 'store' && 'Cursor Store'}
              {tab === 'playground' && 'Live Playground'}
              {tab === 'settings' && 'Settings & Recovery'}
            </h1>
            <p className="text-[11px] text-zinc-500">
              {tab === 'library' &&
                'Hover any preview card to test the cursor live. Click Use Cursor to apply all 17 Windows states.'}
              {tab === 'studio' &&
                'Design a full 17-role cursor suite, draw custom 32×32 pixel cursors, or assemble a hybrid kit.'}
              {tab === 'store' &&
                'Download and activate cursor packs from GitHub releases and RealWorld Cursor Library in one press.'}
              {tab === 'playground' &&
                'Test every variation of your active Windows cursor pack in real time.'}
              {tab === 'settings' &&
                'Adjust cursor scaling, restore backups, or open local pack storage.'}
            </p>
          </div>

          {tab === 'library' && (
            <div className="flex items-center gap-2 shrink-0">
              <button
                type="button"
                onClick={() => setLightBackdrop((v) => !v)}
                title="Toggle light/dark preview cards"
                className="inline-flex items-center gap-1.5 rounded-lg border border-[#2a2a31] bg-[#1a1a1f] hover:bg-[#24242b] px-2.5 py-1.5 text-xs text-zinc-300 transition cursor-pointer"
              >
                {lightBackdrop ? <Moon className="w-3.5 h-3.5" /> : <Sun className="w-3.5 h-3.5" />}
                {lightBackdrop ? 'Dark Grid' : 'Light Grid'}
              </button>
              <button
                type="button"
                onClick={() => handleImportZip(true)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white px-3 py-1.5 text-xs font-semibold text-[#09090b] transition cursor-pointer"
              >
                <Upload className="w-3.5 h-3.5" /> Import .ZIP
              </button>
              <button
                type="button"
                onClick={handleImportFolder}
                className="inline-flex items-center gap-1.5 rounded-lg border border-[#2a2a31] bg-[#1a1a1f] hover:bg-[#24242b] px-3 py-1.5 text-xs font-medium text-zinc-200 transition cursor-pointer"
              >
                <FolderPlus className="w-3.5 h-3.5" /> Folder
              </button>
            </div>
          )}
        </header>

        {/* View Content */}
        <div className="flex-1 overflow-y-auto p-6">
          {tab === 'library' && (
            <div className="flex flex-col gap-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="inline-flex rounded-lg border border-[#26262c] bg-[#141417] p-0.5">
                  {(
                    [
                      ['all', 'All'],
                      ['favorites', 'Favorites'],
                      ['custom', 'Custom & Store'],
                      ['animated', 'Animated'],
                    ] as [LibraryFilter, string][]
                  ).map(([key, label]) => (
                    <button
                      key={key}
                      type="button"
                      onClick={() => setLibFilter(key)}
                      className={`rounded-md px-3 py-1.5 text-xs font-medium transition cursor-pointer ${
                        libFilter === key
                          ? 'bg-[#26262e] text-white'
                          : 'text-zinc-500 hover:text-zinc-200'
                      }`}
                    >
                      {label}
                    </button>
                  ))}
                </div>

                <div className="relative w-full sm:w-64">
                  <Search className="w-3.5 h-3.5 text-zinc-500 absolute left-3 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={libSearch}
                    onChange={(e) => setLibSearch(e.target.value)}
                    placeholder="Filter library..."
                    className="w-full rounded-lg border border-[#27272e] bg-[#141417] pl-8 pr-7 py-1.5 text-xs text-zinc-100 placeholder:text-zinc-600 focus:border-zinc-400 focus:outline-none"
                  />
                  {libSearch && (
                    <button
                      type="button"
                      onClick={() => setLibSearch('')}
                      title="Clear search"
                      className="absolute right-2 top-1/2 -translate-y-1/2 text-zinc-500 hover:text-zinc-200 cursor-pointer"
                    >
                      <X className="w-3.5 h-3.5" />
                    </button>
                  )}
                </div>
              </div>

              {filteredPacks.length === 0 ? (
                <div className="rounded-xl border border-dashed border-[#2a2a31] py-14 text-center space-y-3">
                  <p className="text-xs text-zinc-500">No cursor packs match this filter.</p>
                  <div className="flex items-center justify-center gap-2">
                    <button
                      type="button"
                      onClick={() => setTab('studio')}
                      className="rounded-lg bg-[#f4f4f5] hover:bg-white px-3.5 py-2 text-xs font-semibold text-[#09090b] cursor-pointer"
                    >
                      Create in Studio
                    </button>
                    <button
                      type="button"
                      onClick={() => setTab('store')}
                      className="rounded-lg border border-[#2c2c34] bg-[#1a1a1f] hover:bg-[#24242b] px-3.5 py-2 text-xs font-medium text-zinc-200 cursor-pointer"
                    >
                      Browse Store
                    </button>
                  </div>
                </div>
              ) : (
                <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-3.5">
                  {filteredPacks.map((dto) => (
                    <PackCard
                      key={dto.pack.id}
                      dto={dto}
                      isActive={sysState.activePackId === dto.pack.id}
                      isApplying={applyingId === dto.pack.id}
                      lightBackdrop={lightBackdrop}
                      onApply={handleApplyPack}
                      onInspect={handleInspectPack}
                      onRecolor={handleOpenRecolor}
                      onToggleFavorite={handleToggleFavorite}
                      onDelete={handleDeletePack}
                    />
                  ))}
                </div>
              )}
            </div>
          )}

          {tab === 'studio' && (
            <StudioView
              packs={packs}
              roles={roles}
              initialPixelEdit={pixelEditRequest}
              onClearInitialPixelEdit={() => setPixelEditRequest(null)}
              onError={(msg) => pushToast('error', msg)}
              onPackCreated={(name, applied, nextPacks, nextState) => {
                setPacks(nextPacks);
                setSysState(nextState);
                pushToast(
                  'success',
                  applied
                    ? `Created & activated "${name}"!`
                    : `Saved "${name}" to your library.`
                );
              }}
            />
          )}

          {tab === 'store' && (
            <StoreView
              providers={providers}
              installedPackIds={installedPackIds}
              activePackId={sysState.activePackId}
              progressMap={storeProgress}
              onInstallListing={handleInstallFromStore}
              onApplyInstalledPack={handleApplyPack}
              onOpenExternalUrl={handleOpenExternalUrl}
            />
          )}

          {tab === 'playground' && <PlaygroundView />}

          {tab === 'settings' && (
            <SettingsView
              state={sysState}
              appSettings={appSettings}
              activeArrowPreview={activeArrowPreview}
              dataDir={dataDir}
              onSetCursorSize={handleSetCursorSize}
              onUpdateAppSettings={async (next) => {
                const saved = await bridge.invoke<AppWindowSettings>(
                  'settings.update',
                  next as unknown as Record<string, unknown>
                );
                setAppSettings(saved);
                pushToast('info', 'Updated tray & minimize preferences.');
              }}
              onMinimizeToTray={() => {
                bridge.invoke('window.minimizeToTray').catch(() => {});
              }}
              onResetDefault={handleResetDefault}
              onRestoreOriginal={handleRestoreOriginal}
              onOpenPacksFolder={() => {
                bridge.invoke('system.openPacksFolder').catch(() => {});
              }}
            />
          )}
        </div>
      </main>

      {/* Pack Inspector Modal */}
      {inspected && (
        <PackInspectorModal
          pack={inspected.pack}
          previews={inspected.previews}
          roles={roles}
          isActive={sysState.activePackId === inspected.pack.id}
          onClose={() => setInspected(null)}
          onApply={handleApplyPack}
          onOpenRecolor={handleOpenRecolor}
          onEditRolePixels={(packId, role) => {
            setPixelEditRequest({ packId, role });
            setTab('studio');
          }}
          onPickRoleOverride={handlePickRoleOverride}
          onClearRoleOverride={handleClearRoleOverride}
          onOpenExternalUrl={handleOpenExternalUrl}
        />
      )}

      {/* Universal Color Changer Modal */}
      {recoloringDto && (
        <RecolorModal
          pack={recoloringDto.pack}
          initialPreviews={recoloringDto.previews}
          onClose={() => setRecoloringDto(null)}
          onError={(msg) => pushToast('error', msg)}
          onSaved={(name, applied, nextPacks, nextState) => {
            setPacks(nextPacks);
            setSysState(nextState);
            pushToast(
              'success',
              applied
                ? `Created & activated recolored pack "${name}".`
                : `Saved recolored pack "${name}" to Library.`
            );
          }}
        />
      )}

      {/* Floating Bottom-Right Feedback & Suggestions Button */}
      <FeedbackWidget onToast={pushToast} />

      {/* Toast Stack */}
      <div className="fixed bottom-16 right-4 z-50 flex flex-col gap-2 pointer-events-none">
        {toasts.map((t) => (
          <div
            key={t.id}
            className={`pointer-events-auto flex items-center gap-2 rounded-lg border px-3.5 py-2.5 text-xs font-medium shadow-xl ${
              t.kind === 'error'
                ? 'border-rose-500/35 bg-[#201316] text-rose-200'
                : 'border-[#32323a] bg-[#1a1a1f] text-zinc-100'
            }`}
          >
            <CheckCircle2
              className={`w-3.5 h-3.5 shrink-0 ${
                t.kind === 'error' ? 'text-rose-400' : 'text-emerald-400'
              }`}
            />
            <span>{t.message}</span>
          </div>
        ))}
      </div>
    </div>
  );
};
