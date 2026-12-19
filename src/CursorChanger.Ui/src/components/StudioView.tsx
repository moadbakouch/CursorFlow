import React, { useEffect, useRef, useState } from 'react';
import {
  Crosshair,
  Download,
  Eraser,
  Layers,
  Loader2,
  PaintBucket,
  Pencil,
  Pipette,
  RotateCcw,
  Sparkles,
  Trash2,
} from 'lucide-react';
import { bridge } from '../api/bridge';
import type {
  CursorPack,
  CursorPreviewData,
  CursorRole,
  CursorRoleMetadata,
  PackDto,
  StudioDesignSpec,
  SystemCursorState,
} from '../types';
import { AnimatedCursorPreview } from './AnimatedCursorPreview';
import { LiveHoverPad } from './LiveHoverPad';

interface Props {
  packs: PackDto[];
  roles: CursorRoleMetadata[];
  initialPixelEdit?: { packId: string; role: CursorRole } | null;
  onClearInitialPixelEdit?: () => void;
  onError: (msg: string) => void;
  onPackCreated: (
    packName: string,
    applied: boolean,
    packs: PackDto[],
    state: SystemCursorState
  ) => void;
}

type StudioSubTab = 'designer' | 'pixel' | 'kit';
type PixelTool = 'pencil' | 'eraser' | 'fill' | 'eyedropper' | 'hotspot';

interface RolePixelDraft {
  pixels: Uint8ClampedArray;
  hotspot: { x: number; y: number };
  dirty: boolean;
}

const POINTER_STYLES: { id: StudioDesignSpec['pointerStyle']; label: string }[] = [
  { id: 'sharp', label: 'Sharp' },
  { id: 'rounded', label: 'Rounded' },
  { id: 'dart', label: 'Stealth Dart' },
  { id: 'minimal', label: 'Minimal' },
  { id: 'pixel', label: 'Retro Pixel' },
  { id: 'crosshair', label: 'Crosshair' },
];

const HAND_STYLES: { id: StudioDesignSpec['handStyle']; label: string }[] = [
  { id: 'classic', label: 'Classic' },
  { id: 'minimal', label: 'Minimal' },
  { id: 'ring', label: 'Ring' },
  { id: 'target', label: 'Target' },
];

const TEXT_STYLES: { id: StudioDesignSpec['textStyle']; label: string }[] = [
  { id: 'serif', label: 'Serif' },
  { id: 'slim', label: 'Slim Bar' },
  { id: 'rounded', label: 'Rounded' },
  { id: 'bracket', label: 'Bracket' },
];

const CROSSHAIR_STYLES: { id: StudioDesignSpec['crosshairStyle']; label: string }[] = [
  { id: 'open', label: 'Open' },
  { id: 'dot', label: 'Center Dot' },
  { id: 'brackets', label: 'Brackets' },
  { id: 'plus', label: 'Plus' },
];

const ANIM_STYLES: { id: StudioDesignSpec['animationStyle']; label: string }[] = [
  { id: 'ring', label: 'Smooth Ring' },
  { id: 'orbit', label: 'Dual Orbit' },
  { id: 'pulse', label: 'Pulse Wave' },
  { id: 'radar', label: 'Radar Sweep' },
  { id: 'dots', label: '6-Dot Loop' },
];

const PIXEL_SIZE = 32;

function createRoleStarterDraft(role: CursorRole): RolePixelDraft {
  const buf = new Uint8ClampedArray(PIXEL_SIZE * PIXEL_SIZE * 4);
  const put = (x: number, y: number, r: number, g: number, b: number, a = 255) => {
    if (x < 0 || y < 0 || x >= PIXEL_SIZE || y >= PIXEL_SIZE) return;
    const i = (y * PIXEL_SIZE + x) * 4;
    buf[i] = r;
    buf[i + 1] = g;
    buf[i + 2] = b;
    buf[i + 3] = a;
  };
  const stroke = (x: number, y: number) => put(x, y, 244, 244, 245);
  const fill = (x: number, y: number) => put(x, y, 24, 24, 28);

  if (role === 'IBeam') {
    for (let y = 5; y <= 26; y++) stroke(16, y);
    for (let x = 12; x <= 20; x++) {
      stroke(x, 5);
      stroke(x, 26);
    }
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'Crosshair') {
    for (let i = 5; i <= 12; i++) {
      stroke(16, i);
      stroke(16, 31 - i);
      stroke(i, 16);
      stroke(31 - i, 16);
    }
    put(16, 16, 52, 211, 153);
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'Wait') {
    for (let a = 0; a < 360; a += 6) {
      const rad = (a * Math.PI) / 180;
      const x = Math.round(16 + Math.cos(rad) * 9);
      const y = Math.round(16 + Math.sin(rad) * 9);
      if (a < 240) stroke(x, y);
      else put(x, y, 52, 211, 153);
    }
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'No') {
    for (let a = 0; a < 360; a += 5) {
      const rad = (a * Math.PI) / 180;
      stroke(Math.round(16 + Math.cos(rad) * 9), Math.round(16 + Math.sin(rad) * 9));
    }
    for (let i = 10; i <= 22; i++) stroke(i, i);
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'SizeNS') {
    for (let y = 5; y <= 26; y++) stroke(16, y);
    for (let d = 1; d <= 4; d++) {
      stroke(16 - d, 5 + d);
      stroke(16 + d, 5 + d);
      stroke(16 - d, 26 - d);
      stroke(16 + d, 26 - d);
    }
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'SizeWE') {
    for (let x = 5; x <= 26; x++) stroke(x, 16);
    for (let d = 1; d <= 4; d++) {
      stroke(5 + d, 16 - d);
      stroke(5 + d, 16 + d);
      stroke(26 - d, 16 - d);
      stroke(26 - d, 16 + d);
    }
    return { pixels: buf, hotspot: { x: 16, y: 16 }, dirty: false };
  }

  if (role === 'Hand') {
    for (let y = 4; y <= 18; y++) {
      stroke(9, y);
      fill(10, y);
      stroke(11, y);
    }
    stroke(10, 3);
    for (let y = 15; y <= 25; y++) {
      for (let x = 8; x <= 19; x++) {
        if (x === 8 || x === 19 || y === 15 || y === 25) stroke(x, y);
        else fill(x, y);
      }
    }
    return { pixels: buf, hotspot: { x: 10, y: 3 }, dirty: false };
  }

  // Default Arrow starter
  for (let y = 2; y <= 20; y++) {
    const maxX = Math.min(2 + (y - 2), 14);
    for (let x = 2; x <= maxX; x++) {
      const isEdge = x === 2 || x === maxX || y === 20;
      if (isEdge) stroke(x, y);
      else fill(x, y);
    }
  }
  return { pixels: buf, hotspot: { x: 2, y: 2 }, dirty: false };
}

function rgbaToBase64(bytes: Uint8ClampedArray): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary);
}

function base64ToRgba(b64: string): Uint8ClampedArray {
  const bin = atob(b64);
  const out = new Uint8ClampedArray(bin.length);
  for (let i = 0; i < bin.length; i++) {
    out[i] = bin.charCodeAt(i);
  }
  return out;
}

function hexToRgb(hex: string): [number, number, number] {
  const clean = hex.replace('#', '');
  const n = parseInt(clean, 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

function rgbToHex(r: number, g: number, b: number): string {
  return (
    '#' +
    [r, g, b]
      .map((v) => v.toString(16).padStart(2, '0'))
      .join('')
  );
}

export const StudioView: React.FC<Props> = ({
  packs,
  roles,
  initialPixelEdit,
  onClearInitialPixelEdit,
  onError,
  onPackCreated,
}) => {
  const [subTab, setSubTab] = useState<StudioSubTab>('designer');

  // --- 1. Suite Designer State (All 17 Roles) ---
  const [spec, setSpec] = useState<StudioDesignSpec>({
    name: 'Graphite Dart',
    pointerStyle: 'dart',
    animationStyle: 'ring',
    handStyle: 'classic',
    textStyle: 'serif',
    crosshairStyle: 'open',
    fillHex: '#18181b',
    outlineHex: '#f4f4f5',
    accentHex: '#34d399',
    outlineWidth: 1.5,
    scale: 1.0,
    dropShadow: true,
    resolution: 32,
  });
  const [studioPreviews, setStudioPreviews] = useState<CursorPreviewData[]>([]);
  const [loadingStudioPreview, setLoadingStudioPreview] = useState(false);
  const [creatingPack, setCreatingPack] = useState(false);

  useEffect(() => {
    if (subTab !== 'designer') return;
    let cancelled = false;
    const t = window.setTimeout(async () => {
      setLoadingStudioPreview(true);
      try {
        const res = await bridge.invoke<{ previews: CursorPreviewData[] }>(
          'studio.preview',
          { spec, allRoles: true }
        );
        if (!cancelled) setStudioPreviews(res.previews || []);
      } catch {
        // Keep last preview
      } finally {
        if (!cancelled) setLoadingStudioPreview(false);
      }
    }, 100);
    return () => {
      cancelled = true;
      window.clearTimeout(t);
    };
  }, [spec, subTab]);

  const handleCreateStudioPack = async (applyImmediately: boolean) => {
    setCreatingPack(true);
    try {
      const res = await bridge.invoke<{
        pack: CursorPack;
        packs: PackDto[];
        state: SystemCursorState;
      }>('studio.createPack', { spec, applyImmediately });
      onPackCreated(res.pack.name, applyImmediately, res.packs, res.state);
    } catch (err: any) {
      onError(err?.message || 'Failed to create cursor pack.');
    } finally {
      setCreatingPack(false);
    }
  };

  // --- 2. Multi-Role Pixel & Hotspot Editor State ---
  const [pixelRole, setPixelRole] = useState<CursorRole>('Arrow');
  const [drafts, setDrafts] = useState<Partial<Record<CursorRole, RolePixelDraft>>>(() => ({
    Arrow: createRoleStarterDraft('Arrow'),
  }));
  const [pixelTool, setPixelTool] = useState<PixelTool>('pencil');
  const [brushColor, setBrushColor] = useState('#f4f4f5');
  const [loadSourcePackId, setLoadSourcePackId] = useState<string>(packs[0]?.pack.id || '');
  const [loadingExisting, setLoadingExisting] = useState(false);
  const [pixelTargetPackId, setPixelTargetPackId] = useState<string>('__new__');
  const [pixelNewPackName, setPixelNewPackName] = useState('My Custom Pixel Pack');
  const [isDrawing, setIsDrawing] = useState(false);
  const [savingPixel, setSavingPixel] = useState(false);
  const [pixelPreviewUrl, setPixelPreviewUrl] = useState<string>('');
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  const activeDraft: RolePixelDraft = drafts[pixelRole] ?? createRoleStarterDraft(pixelRole);

  const updateActiveDraft = (updater: (prev: RolePixelDraft) => RolePixelDraft) => {
    setDrafts((prev) => {
      const cur = prev[pixelRole] ?? createRoleStarterDraft(pixelRole);
      return { ...prev, [pixelRole]: updater(cur) };
    });
  };

  const loadExistingCursorIntoEditor = async (packId: string, role: CursorRole) => {
    if (!packId) return;
    setLoadingExisting(true);
    try {
      const res = await bridge.invoke<{
        width: number;
        height: number;
        hotspotX: number;
        hotspotY: number;
        rgbaBase64: string;
        packName: string;
      }>('studio.loadRolePixels', { packId, role });

      const rgba = base64ToRgba(res.rgbaBase64);
      setPixelRole(role);
      setDrafts((prev) => ({
        ...prev,
        [role]: {
          pixels: rgba,
          hotspot: { x: res.hotspotX, y: res.hotspotY },
          dirty: true,
        },
      }));
      setPixelTargetPackId(packId);
      setLoadSourcePackId(packId);
    } catch (err: any) {
      onError(err?.message || 'Could not load cursor into pixel editor.');
    } finally {
      setLoadingExisting(false);
    }
  };

  // Support jumping directly from Pack Inspector -> "Edit Pixels"
  useEffect(() => {
    if (!initialPixelEdit) return;
    setSubTab('pixel');
    loadExistingCursorIntoEditor(initialPixelEdit.packId, initialPixelEdit.role);
    onClearInitialPixelEdit?.();
  }, [initialPixelEdit]);

  useEffect(() => {
    const { pixels, hotspot } = activeDraft;
    const off = document.createElement('canvas');
    off.width = PIXEL_SIZE;
    off.height = PIXEL_SIZE;
    const ctx = off.getContext('2d');
    if (ctx) {
      const imgData = new ImageData(new Uint8ClampedArray(pixels), PIXEL_SIZE, PIXEL_SIZE);
      ctx.putImageData(imgData, 0, 0);
      setPixelPreviewUrl(off.toDataURL('image/png'));
    }

    const canvas = canvasRef.current;
    if (!canvas) return;
    const displayCtx = canvas.getContext('2d');
    if (!displayCtx) return;

    const cell = canvas.width / PIXEL_SIZE;
    displayCtx.clearRect(0, 0, canvas.width, canvas.height);

    for (let y = 0; y < PIXEL_SIZE; y++) {
      for (let x = 0; x < PIXEL_SIZE; x++) {
        displayCtx.fillStyle = (x + y) % 2 === 0 ? '#16161a' : '#1d1d22';
        displayCtx.fillRect(x * cell, y * cell, cell, cell);

        const idx = (y * PIXEL_SIZE + x) * 4;
        const a = pixels[idx + 3];
        if (a > 0) {
          displayCtx.fillStyle = `rgba(${pixels[idx]},${pixels[idx + 1]},${pixels[idx + 2]},${a / 255})`;
          displayCtx.fillRect(x * cell, y * cell, cell, cell);
        }
      }
    }

    displayCtx.strokeStyle = 'rgba(255,255,255,0.05)';
    displayCtx.lineWidth = 1;
    for (let i = 0; i <= PIXEL_SIZE; i++) {
      displayCtx.beginPath();
      displayCtx.moveTo(i * cell, 0);
      displayCtx.lineTo(i * cell, canvas.height);
      displayCtx.stroke();
      displayCtx.beginPath();
      displayCtx.moveTo(0, i * cell);
      displayCtx.lineTo(canvas.width, i * cell);
      displayCtx.stroke();
    }

    displayCtx.strokeStyle = '#ef4444';
    displayCtx.lineWidth = 2;
    displayCtx.strokeRect(hotspot.x * cell + 1, hotspot.y * cell + 1, cell - 2, cell - 2);
  }, [activeDraft, subTab, pixelRole]);

  const applyPixelAt = (e: React.MouseEvent<HTMLCanvasElement>) => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const rect = canvas.getBoundingClientRect();
    const x = Math.floor(((e.clientX - rect.left) / rect.width) * PIXEL_SIZE);
    const y = Math.floor(((e.clientY - rect.top) / rect.height) * PIXEL_SIZE);
    if (x < 0 || y < 0 || x >= PIXEL_SIZE || y >= PIXEL_SIZE) return;

    if (pixelTool === 'hotspot') {
      updateActiveDraft((d) => ({ ...d, hotspot: { x, y }, dirty: true }));
      return;
    }

    if (pixelTool === 'eyedropper') {
      const i = (y * PIXEL_SIZE + x) * 4;
      if (activeDraft.pixels[i + 3] > 0) {
        setBrushColor(
          rgbToHex(activeDraft.pixels[i], activeDraft.pixels[i + 1], activeDraft.pixels[i + 2])
        );
        setPixelTool('pencil');
      }
      return;
    }

    updateActiveDraft((d) => {
      const next = new Uint8ClampedArray(d.pixels);
      if (pixelTool === 'fill') {
        const startIdx = (y * PIXEL_SIZE + x) * 4;
        const target = [next[startIdx], next[startIdx + 1], next[startIdx + 2], next[startIdx + 3]];
        const [fr, fg, fb] = hexToRgb(brushColor);
        if (target[0] === fr && target[1] === fg && target[2] === fb && target[3] === 255) return d;

        const queue: [number, number][] = [[x, y]];
        const visited = new Uint8Array(PIXEL_SIZE * PIXEL_SIZE);
        while (queue.length > 0) {
          const [cx, cy] = queue.shift()!;
          const vKey = cy * PIXEL_SIZE + cx;
          if (visited[vKey]) continue;
          visited[vKey] = 1;

          const ci = vKey * 4;
          if (
            next[ci] !== target[0] ||
            next[ci + 1] !== target[1] ||
            next[ci + 2] !== target[2] ||
            next[ci + 3] !== target[3]
          ) {
            continue;
          }
          next[ci] = fr;
          next[ci + 1] = fg;
          next[ci + 2] = fb;
          next[ci + 3] = 255;

          if (cx > 0) queue.push([cx - 1, cy]);
          if (cx < PIXEL_SIZE - 1) queue.push([cx + 1, cy]);
          if (cy > 0) queue.push([cx, cy - 1]);
          if (cy < PIXEL_SIZE - 1) queue.push([cx, cy + 1]);
        }
        return { ...d, pixels: next, dirty: true };
      }

      const idx = (y * PIXEL_SIZE + x) * 4;
      if (pixelTool === 'eraser') {
        next[idx] = next[idx + 1] = next[idx + 2] = next[idx + 3] = 0;
      } else {
        const [r, g, b] = hexToRgb(brushColor);
        next[idx] = r;
        next[idx + 1] = g;
        next[idx + 2] = b;
        next[idx + 3] = 255;
      }
      return { ...d, pixels: next, dirty: true };
    });
  };

  const editedRolesList = Object.entries(drafts).filter(([, d]) => d?.dirty) as [
    CursorRole,
    RolePixelDraft
  ][];

  const handleSavePixelRoles = async (applyImmediately: boolean) => {
    setSavingPixel(true);
    try {
      // Save all edited roles (or at least the currently active role canvas)
      const toSave: [CursorRole, RolePixelDraft][] =
        editedRolesList.length > 0 ? editedRolesList : [[pixelRole, activeDraft]];

      const res = await bridge.invoke<{
        pack: CursorPack;
        packs: PackDto[];
        state: SystemCursorState;
      }>('studio.saveMultiPixelCursors', {
        targetPackId: pixelTargetPackId === '__new__' ? null : pixelTargetPackId,
        newPackName: pixelNewPackName,
        applyImmediately,
        roles: toSave.map(([role, d]) => ({
          role,
          width: PIXEL_SIZE,
          height: PIXEL_SIZE,
          hotspotX: d.hotspot.x,
          hotspotY: d.hotspot.y,
          rgbaBase64: rgbaToBase64(d.pixels),
        })),
      });
      onPackCreated(res.pack.name, applyImmediately, res.packs, res.state);
    } catch (err: any) {
      onError(err?.message || 'Failed to save pixel cursor(s).');
    } finally {
      setSavingPixel(false);
    }
  };

  // --- 3. Mix-and-Match Kit Picker State ---
  const [kitName, setKitName] = useState('My Hybrid Cursor Kit');
  const [roleMap, setRoleMap] = useState<Partial<Record<CursorRole, string>>>(() => {
    const defaultId = packs[0]?.pack.id;
    const init: Partial<Record<CursorRole, string>> = {};
    if (defaultId) {
      roles.forEach((r) => {
        init[r.role] = defaultId;
      });
    }
    return init;
  });
  const [fullPreviewsCache, setFullPreviewsCache] = useState<Record<string, CursorPreviewData[]>>({});
  const [assemblingKit, setAssemblingKit] = useState(false);

  useEffect(() => {
    if (subTab !== 'kit') return;
    const neededIds = Array.from(
      new Set(Object.values(roleMap).filter((id): id is string => Boolean(id)))
    ).filter((id) => !fullPreviewsCache[id]);

    if (neededIds.length === 0) return;

    let cancelled = false;
    neededIds.forEach(async (packId) => {
      try {
        const res = await bridge.invoke<{ previews: CursorPreviewData[] }>(
          'library.inspectPack',
          { packId }
        );
        if (!cancelled) {
          setFullPreviewsCache((prev) => ({ ...prev, [packId]: res.previews || [] }));
        }
      } catch {
        // Ignore individual preview error
      }
    });

    return () => {
      cancelled = true;
    };
  }, [subTab, roleMap, fullPreviewsCache]);

  const fillAllKitRolesFrom = (packId: string) => {
    const next: Partial<Record<CursorRole, string>> = {};
    roles.forEach((r) => {
      next[r.role] = packId;
    });
    setRoleMap(next);
  };

  const handleAssembleKit = async (applyImmediately: boolean) => {
    setAssemblingKit(true);
    try {
      const res = await bridge.invoke<{
        pack: CursorPack;
        packs: PackDto[];
        state: SystemCursorState;
      }>('studio.assembleKit', {
        kitName,
        roleMap,
        applyImmediately,
      });
      onPackCreated(res.pack.name, applyImmediately, res.packs, res.state);
    } catch (err: any) {
      onError(err?.message || 'Failed to build hybrid kit.');
    } finally {
      setAssemblingKit(false);
    }
  };

  return (
    <div className="flex flex-col gap-5">
      {/* Studio Mode Switcher */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="inline-flex rounded-xl border border-[#27272d] bg-[#141417] p-1">
          <button
            type="button"
            onClick={() => setSubTab('designer')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-3.5 py-2 text-xs font-semibold transition cursor-pointer ${
              subTab === 'designer'
                ? 'bg-[#26262e] text-white'
                : 'text-zinc-400 hover:text-zinc-200'
            }`}
          >
            <Sparkles className="w-3.5 h-3.5" /> Full 17-Role Designer
          </button>
          <button
            type="button"
            onClick={() => setSubTab('pixel')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-3.5 py-2 text-xs font-semibold transition cursor-pointer ${
              subTab === 'pixel'
                ? 'bg-[#26262e] text-white'
                : 'text-zinc-400 hover:text-zinc-200'
            }`}
          >
            <Pencil className="w-3.5 h-3.5" /> Pixel Editor (.CUR)
          </button>
          <button
            type="button"
            onClick={() => setSubTab('kit')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-3.5 py-2 text-xs font-semibold transition cursor-pointer ${
              subTab === 'kit'
                ? 'bg-[#26262e] text-white'
                : 'text-zinc-400 hover:text-zinc-200'
            }`}
          >
            <Layers className="w-3.5 h-3.5" /> Mix-and-Match Kit Picker
          </button>
        </div>
      </div>

      {/* TAB 1: FULL 17-ROLE SUITE DESIGNER */}
      {subTab === 'designer' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          {/* Left Controls */}
          <div className="lg:col-span-5 rounded-xl border border-[#27272b] bg-[#161619] p-5 space-y-4">
            <div className="space-y-1.5">
              <label className="text-xs font-medium text-zinc-300">Pack Name</label>
              <input
                type="text"
                value={spec.name}
                onChange={(e) => setSpec({ ...spec, name: e.target.value })}
                className="w-full rounded-lg border border-[#2c2c34] bg-[#101013] px-3 py-2 text-xs text-zinc-100 focus:border-zinc-400 focus:outline-none"
              />
            </div>

            {/* Normal Pointer Shape */}
            <div className="space-y-1.5">
              <label className="text-xs font-medium text-zinc-300">Normal Pointer (Arrow)</label>
              <div className="grid grid-cols-3 gap-1.5">
                {POINTER_STYLES.map((st) => (
                  <button
                    key={st.id}
                    type="button"
                    onClick={() => setSpec({ ...spec, pointerStyle: st.id })}
                    className={`rounded-lg border px-2 py-1.5 text-[11px] font-medium transition cursor-pointer ${
                      spec.pointerStyle === st.id
                        ? 'border-zinc-200 bg-[#f4f4f5] text-[#09090b] font-semibold'
                        : 'border-[#292930] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                    }`}
                  >
                    {st.label}
                  </button>
                ))}
              </div>
            </div>

            {/* Hover / Link (Hand) + Text Select (IBeam) */}
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <label className="text-xs font-medium text-zinc-300">Hover / Link (Hand)</label>
                <div className="grid grid-cols-2 gap-1">
                  {HAND_STYLES.map((st) => (
                    <button
                      key={st.id}
                      type="button"
                      onClick={() => setSpec({ ...spec, handStyle: st.id })}
                      className={`rounded-md border px-2 py-1 text-[11px] font-medium transition cursor-pointer ${
                        spec.handStyle === st.id
                          ? 'border-zinc-300 bg-[#26262e] text-white'
                          : 'border-[#28282f] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                      }`}
                    >
                      {st.label}
                    </button>
                  ))}
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-xs font-medium text-zinc-300">Text Select (IBeam)</label>
                <div className="grid grid-cols-2 gap-1">
                  {TEXT_STYLES.map((st) => (
                    <button
                      key={st.id}
                      type="button"
                      onClick={() => setSpec({ ...spec, textStyle: st.id })}
                      className={`rounded-md border px-2 py-1 text-[11px] font-medium transition cursor-pointer ${
                        spec.textStyle === st.id
                          ? 'border-zinc-300 bg-[#26262e] text-white'
                          : 'border-[#28282f] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                      }`}
                    >
                      {st.label}
                    </button>
                  ))}
                </div>
              </div>
            </div>

            {/* Crosshair Style */}
            <div className="space-y-1.5">
              <label className="text-xs font-medium text-zinc-300">Precision Crosshair</label>
              <div className="grid grid-cols-4 gap-1.5">
                {CROSSHAIR_STYLES.map((st) => (
                  <button
                    key={st.id}
                    type="button"
                    onClick={() => setSpec({ ...spec, crosshairStyle: st.id })}
                    className={`rounded-md border px-2 py-1 text-[11px] font-medium transition cursor-pointer ${
                      spec.crosshairStyle === st.id
                        ? 'border-zinc-300 bg-[#26262e] text-white'
                        : 'border-[#28282f] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                    }`}
                  >
                    {st.label}
                  </button>
                ))}
              </div>
            </div>

            {/* Busy & Working Animation Style */}
            <div className="space-y-1.5">
              <label className="text-xs font-medium text-zinc-300">
                Busy &amp; Working Animation (.ani)
              </label>
              <div className="grid grid-cols-3 gap-1.5">
                {ANIM_STYLES.map((st) => (
                  <button
                    key={st.id}
                    type="button"
                    onClick={() => setSpec({ ...spec, animationStyle: st.id })}
                    className={`rounded-md border px-2 py-1.5 text-[11px] font-medium transition cursor-pointer ${
                      spec.animationStyle === st.id
                        ? 'border-zinc-200 bg-[#26262e] text-white'
                        : 'border-[#292930] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                    }`}
                  >
                    {st.label}
                  </button>
                ))}
              </div>
            </div>

            {/* 3 Color Pickers */}
            <div className="grid grid-cols-3 gap-2">
              {(
                [
                  ['Fill', 'fillHex'],
                  ['Outline', 'outlineHex'],
                  ['Accent', 'accentHex'],
                ] as const
              ).map(([label, key]) => (
                <label
                  key={key}
                  className="flex flex-col gap-1 rounded-lg border border-[#28282f] bg-[#121215] p-2 cursor-pointer"
                >
                  <span className="text-[10px] text-zinc-400">{label}</span>
                  <div className="flex items-center gap-1.5">
                    <input
                      type="color"
                      value={spec[key]}
                      onChange={(e) => setSpec({ ...spec, [key]: e.target.value })}
                      className="w-5 h-5 rounded border-0 bg-transparent cursor-pointer"
                    />
                    <span className="text-[10px] font-mono text-zinc-400 uppercase">
                      {spec[key]}
                    </span>
                  </div>
                </label>
              ))}
            </div>

            {/* Sliders */}
            <div className="grid grid-cols-2 gap-3 pt-1">
              <div className="space-y-1">
                <div className="flex justify-between text-[11px]">
                  <span className="text-zinc-400">Outline</span>
                  <span className="font-mono text-zinc-300">{spec.outlineWidth.toFixed(1)}px</span>
                </div>
                <input
                  type="range"
                  min={0.6}
                  max={2.8}
                  step={0.1}
                  value={spec.outlineWidth}
                  onChange={(e) =>
                    setSpec({ ...spec, outlineWidth: Number(e.target.value) })
                  }
                  className="studio-slider w-full"
                />
              </div>

              <div className="space-y-1">
                <div className="flex justify-between text-[11px]">
                  <span className="text-zinc-400">Scale</span>
                  <span className="font-mono text-zinc-300">
                    {Math.round(spec.scale * 100)}%
                  </span>
                </div>
                <input
                  type="range"
                  min={0.75}
                  max={1.15}
                  step={0.05}
                  value={spec.scale}
                  onChange={(e) => setSpec({ ...spec, scale: Number(e.target.value) })}
                  className="studio-slider w-full"
                />
              </div>
            </div>

            <div className="flex items-center justify-between">
              <label className="inline-flex items-center gap-2 text-xs text-zinc-300 cursor-pointer">
                <input
                  type="checkbox"
                  checked={spec.dropShadow}
                  onChange={(e) => setSpec({ ...spec, dropShadow: e.target.checked })}
                  className="rounded accent-zinc-200"
                />
                Soft Drop Shadow
              </label>

              <div className="inline-flex rounded-lg border border-[#292930] bg-[#121215] p-0.5 text-[11px]">
                {[32, 48].map((res) => (
                  <button
                    key={res}
                    type="button"
                    onClick={() => setSpec({ ...spec, resolution: res })}
                    className={`px-2 py-0.5 rounded-md cursor-pointer ${
                      spec.resolution === res
                        ? 'bg-[#26262e] text-white font-semibold'
                        : 'text-zinc-500'
                    }`}
                  >
                    {res}px
                  </button>
                ))}
              </div>
            </div>

            <div className="pt-1 flex items-center gap-2">
              <button
                type="button"
                disabled={creatingPack}
                onClick={() => handleCreateStudioPack(true)}
                className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white px-4 py-2.5 text-xs font-semibold text-[#09090b] transition cursor-pointer disabled:opacity-50"
              >
                {creatingPack && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                Create &amp; Use All 17 Roles
              </button>
              <button
                type="button"
                disabled={creatingPack}
                onClick={() => handleCreateStudioPack(false)}
                className="rounded-lg border border-[#2c2c34] bg-[#1e1e23] hover:bg-[#282830] px-3.5 py-2.5 text-xs font-medium text-zinc-200 transition cursor-pointer disabled:opacity-50"
              >
                Save Only
              </button>
            </div>
          </div>

          {/* Right: ALL 17 Roles Live Preview + Hover Pad */}
          <div className="lg:col-span-7 flex flex-col gap-4">
            <div className="rounded-xl border border-[#27272b] bg-[#161619] p-4 space-y-3">
              <div className="flex items-center justify-between">
                <div>
                  <h3 className="text-sm font-semibold text-zinc-100">
                    All 17 Generated Cursor States (Live)
                  </h3>
                  <p className="text-[11px] text-zinc-500">
                    Normal, Hover, Text Select, Busy (.ani), Working (.ani), Crosshair, Resize &amp; more.
                  </p>
                </div>
                {loadingStudioPreview && (
                  <Loader2 className="w-4 h-4 animate-spin text-zinc-400" />
                )}
              </div>

              <div className="checker-dark rounded-xl border border-[#27272d] p-3 grid grid-cols-3 sm:grid-cols-6 gap-2">
                {roles.map((meta) => {
                  const prev = studioPreviews.find((x) => x.role === meta.role);
                  return (
                    <div
                      key={meta.role}
                      title={meta.displayName}
                      className="flex flex-col items-center justify-center gap-1 py-2 px-1 rounded-lg bg-[#111114]/75 border border-[#232329]"
                    >
                      <AnimatedCursorPreview preview={prev} size={34} showHotspot />
                      <span className="text-[10px] text-zinc-400 truncate max-w-full">
                        {meta.shortLabel}
                      </span>
                    </div>
                  );
                })}
              </div>
            </div>

            <LiveHoverPad
              previews={studioPreviews}
              title="Interactive Studio Preview Pad"
            />
          </div>
        </div>
      )}

      {/* TAB 2: MULTI-ROLE 32x32 PIXEL & HOTSPOT EDITOR (SUPPORTS LOADING EXISTING .CUR FILES!) */}
      {subTab === 'pixel' && (
        <div className="flex flex-col gap-4">
          {/* Role Selector Bar + Load Existing .cur */}
          <div className="rounded-xl border border-[#27272b] bg-[#161619] p-3.5 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-xs font-medium text-zinc-300">
                Select Role to Draw or Edit ({editedRolesList.length} modified in session)
              </span>
              <div className="flex items-center gap-2">
                <select
                  value={loadSourcePackId}
                  onChange={(e) => setLoadSourcePackId(e.target.value)}
                  className="rounded-lg border border-[#2c2c34] bg-[#111114] px-2.5 py-1.5 text-xs text-zinc-200 focus:outline-none max-w-[220px]"
                >
                  {packs.map((p) => (
                    <option key={p.pack.id} value={p.pack.id}>
                      {p.pack.name}
                    </option>
                  ))}
                </select>
                <button
                  type="button"
                  disabled={loadingExisting || !loadSourcePackId}
                  onClick={() => loadExistingCursorIntoEditor(loadSourcePackId, pixelRole)}
                  className="inline-flex items-center gap-1.5 rounded-lg border border-[#30303a] bg-[#222229] hover:bg-[#2c2c35] px-3 py-1.5 text-xs font-medium text-zinc-100 transition cursor-pointer disabled:opacity-50"
                >
                  {loadingExisting ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Download className="w-3.5 h-3.5" />
                  )}
                  Load Existing .CUR
                </button>
              </div>
            </div>

            <div className="flex flex-wrap gap-1.5">
              {roles.map((meta) => {
                const isSelected = pixelRole === meta.role;
                const isDirty = Boolean(drafts[meta.role]?.dirty);
                return (
                  <button
                    key={meta.role}
                    type="button"
                    onClick={() => setPixelRole(meta.role)}
                    className={`inline-flex items-center gap-1.5 rounded-md border px-2.5 py-1 text-[11px] font-medium transition cursor-pointer ${
                      isSelected
                        ? 'border-zinc-200 bg-[#f4f4f5] text-[#09090b] font-semibold'
                        : 'border-[#27272e] bg-[#121215] text-zinc-400 hover:text-zinc-200'
                    }`}
                  >
                    {isDirty && (
                      <span
                        className={`w-1.5 h-1.5 rounded-full ${
                          isSelected ? 'bg-emerald-600' : 'bg-emerald-400'
                        }`}
                      />
                    )}
                    {meta.shortLabel}
                  </button>
                );
              })}
            </div>
          </div>

          <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
            <div className="lg:col-span-7 rounded-xl border border-[#27272b] bg-[#161619] p-5 flex flex-col items-center gap-4">
              {/* Toolbar */}
              <div className="w-full flex flex-wrap items-center justify-between gap-2">
                <div className="inline-flex rounded-lg border border-[#28282f] bg-[#111114] p-1 gap-1">
                  {(
                    [
                      ['pencil', Pencil, 'Draw'],
                      ['eraser', Eraser, 'Erase'],
                      ['fill', PaintBucket, 'Fill'],
                      ['eyedropper', Pipette, 'Pick'],
                      ['hotspot', Crosshair, 'Hotspot'],
                    ] as const
                  ).map(([toolId, Icon, label]) => (
                    <button
                      key={toolId}
                      type="button"
                      onClick={() => setPixelTool(toolId)}
                      className={`inline-flex items-center gap-1 rounded-md px-2.5 py-1.5 text-[11px] font-medium transition cursor-pointer ${
                        pixelTool === toolId
                          ? 'bg-[#f4f4f5] text-[#09090b] font-semibold'
                          : 'text-zinc-400 hover:text-zinc-200'
                      }`}
                    >
                      <Icon className="w-3.5 h-3.5" /> {label}
                    </button>
                  ))}
                </div>

                <div className="flex items-center gap-1.5">
                  <input
                    type="color"
                    value={brushColor}
                    onChange={(e) => setBrushColor(e.target.value)}
                    className="w-7 h-7 rounded border-0 bg-transparent cursor-pointer"
                    title="Brush Color"
                  />
                  <button
                    type="button"
                    onClick={() =>
                      updateActiveDraft(() => ({
                        ...createRoleStarterDraft(pixelRole),
                        dirty: true,
                      }))
                    }
                    title={`Reset to starter ${pixelRole} template`}
                    className="p-1.5 rounded-lg border border-[#292930] bg-[#1d1d22] text-zinc-400 hover:text-zinc-200 cursor-pointer"
                  >
                    <RotateCcw className="w-3.5 h-3.5" />
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      updateActiveDraft((d) => ({
                        ...d,
                        pixels: new Uint8ClampedArray(PIXEL_SIZE * PIXEL_SIZE * 4),
                        dirty: true,
                      }))
                    }
                    title="Clear canvas"
                    className="p-1.5 rounded-lg border border-[#292930] bg-[#1d1d22] text-zinc-400 hover:text-rose-400 cursor-pointer"
                  >
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                </div>
              </div>

              {/* 32x32 Canvas */}
              <canvas
                ref={canvasRef}
                width={384}
                height={384}
                onMouseDown={(e) => {
                  setIsDrawing(true);
                  applyPixelAt(e);
                }}
                onMouseMove={(e) => {
                  if (isDrawing && (pixelTool === 'pencil' || pixelTool === 'eraser')) {
                    applyPixelAt(e);
                  }
                }}
                onMouseUp={() => setIsDrawing(false)}
                onMouseLeave={() => setIsDrawing(false)}
                className="rounded-lg border border-[#2e2e36] cursor-crosshair touch-none max-w-full"
              />
              <p className="text-[11px] text-zinc-500">
                Editing <strong className="text-zinc-300">{pixelRole}</strong> · Red square marks click hotspot:{' '}
                <code>
                  ({activeDraft.hotspot.x}, {activeDraft.hotspot.y})
                </code>
              </p>
            </div>

            {/* Right Export & Live Test */}
            <div className="lg:col-span-5 rounded-xl border border-[#27272b] bg-[#161619] p-5 flex flex-col gap-4">
              <div className="space-y-2">
                <h3 className="text-sm font-semibold text-zinc-100">Live 1:1 &amp; Hover Test</h3>
                <div
                  style={{
                    cursor: pixelPreviewUrl
                      ? `url("${pixelPreviewUrl}") ${activeDraft.hotspot.x} ${activeDraft.hotspot.y}, crosshair`
                      : 'default',
                  }}
                  className="checker-dark rounded-xl border border-[#28282f] p-6 flex items-center justify-center gap-6"
                >
                  {pixelPreviewUrl && (
                    <>
                      <div className="flex flex-col items-center gap-1">
                        <img
                          src={pixelPreviewUrl}
                          alt="1x preview"
                          className="w-8 h-8"
                          style={{ imageRendering: 'pixelated' }}
                        />
                        <span className="text-[10px] text-zinc-500">1x (32px)</span>
                      </div>
                      <div className="flex flex-col items-center gap-1">
                        <img
                          src={pixelPreviewUrl}
                          alt="2x preview"
                          className="w-16 h-16"
                          style={{ imageRendering: 'pixelated' }}
                        />
                        <span className="text-[10px] text-zinc-500">2x (64px)</span>
                      </div>
                    </>
                  )}
                </div>
                <p className="text-[11px] text-zinc-500">
                  Hover inside the checkerboard above to test this cursor live. Switch roles at the top to draw or edit multiple variations before saving.
                </p>
              </div>

              <div className="space-y-3">
                <div className="space-y-1">
                  <label className="text-xs font-medium text-zinc-300">Save Destination</label>
                  <select
                    value={pixelTargetPackId}
                    onChange={(e) => setPixelTargetPackId(e.target.value)}
                    className="w-full rounded-lg border border-[#2c2c34] bg-[#111114] px-3 py-2 text-xs text-zinc-100 focus:outline-none"
                  >
                    <option value="__new__">Create as Brand-New Cursor Pack</option>
                    {packs.map((p) => (
                      <option key={p.pack.id} value={p.pack.id}>
                        Save into "{p.pack.name}"
                      </option>
                    ))}
                  </select>
                </div>

                {pixelTargetPackId === '__new__' && (
                  <div className="space-y-1">
                    <label className="text-xs font-medium text-zinc-300">New Pack Name</label>
                    <input
                      type="text"
                      value={pixelNewPackName}
                      onChange={(e) => setPixelNewPackName(e.target.value)}
                      className="w-full rounded-lg border border-[#2c2c34] bg-[#111114] px-3 py-2 text-xs text-zinc-100 focus:outline-none"
                    />
                  </div>
                )}
              </div>

              <div className="mt-auto pt-2 flex gap-2">
                <button
                  type="button"
                  disabled={savingPixel}
                  onClick={() => handleSavePixelRoles(true)}
                  className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white px-4 py-2.5 text-xs font-semibold text-[#09090b] cursor-pointer disabled:opacity-50"
                >
                  {savingPixel && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                  Save {Math.max(1, editedRolesList.length)} Role
                  {editedRolesList.length > 1 ? 's' : ''} &amp; Apply
                </button>
                <button
                  type="button"
                  disabled={savingPixel}
                  onClick={() => handleSavePixelRoles(false)}
                  className="rounded-lg border border-[#2c2c34] bg-[#1e1e23] hover:bg-[#282830] px-3.5 py-2.5 text-xs font-medium text-zinc-200 cursor-pointer disabled:opacity-50"
                >
                  Save
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* TAB 3: MIX-AND-MATCH KIT PICKER */}
      {subTab === 'kit' && (
        <div className="rounded-xl border border-[#27272b] bg-[#161619] p-5 space-y-5">
          <div className="flex flex-wrap items-end justify-between gap-4">
            <div className="flex-1 min-w-[220px] space-y-1.5">
              <label className="text-xs font-medium text-zinc-300">Custom Kit Name</label>
              <input
                type="text"
                value={kitName}
                onChange={(e) => setKitName(e.target.value)}
                className="w-full rounded-lg border border-[#2c2c34] bg-[#111114] px-3 py-2 text-xs text-zinc-100 focus:outline-none"
              />
            </div>

            <div className="space-y-1.5">
              <label className="text-xs font-medium text-zinc-400">
                Quick-Fill Base Pack
              </label>
              <select
                onChange={(e) => {
                  if (e.target.value) fillAllKitRolesFrom(e.target.value);
                }}
                defaultValue=""
                className="rounded-lg border border-[#2c2c34] bg-[#111114] px-3 py-2 text-xs text-zinc-200 focus:outline-none"
              >
                <option value="" disabled>
                  Fill all 17 roles from...
                </option>
                {packs.map((p) => (
                  <option key={p.pack.id} value={p.pack.id}>
                    {p.pack.name}
                  </option>
                ))}
              </select>
            </div>

            <button
              type="button"
              disabled={assemblingKit}
              onClick={() => handleAssembleKit(true)}
              className="inline-flex items-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white px-4 py-2 text-xs font-semibold text-[#09090b] cursor-pointer disabled:opacity-50"
            >
              {assemblingKit && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              Build &amp; Use Hybrid Kit
            </button>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
            {roles.map((meta) => {
              const selectedPackId = roleMap[meta.role] || '';
              const fullList = selectedPackId ? fullPreviewsCache[selectedPackId] : undefined;
              const sourceDto = packs.find((p) => p.pack.id === selectedPackId);
              const preview =
                fullList?.find((pr) => pr.role === meta.role) ??
                sourceDto?.previews.find((pr) => pr.role === meta.role);

              return (
                <div
                  key={meta.role}
                  className="flex items-center gap-3 rounded-lg border border-[#26262c] bg-[#121215] p-3"
                >
                  <div className="checker-dark w-11 h-11 rounded-lg border border-[#26262c] flex items-center justify-center shrink-0">
                    <AnimatedCursorPreview
                      preview={preview}
                      size={30}
                      fallbackLabel={meta.shortLabel.slice(0, 3)}
                    />
                  </div>
                  <div className="min-w-0 flex-1 space-y-1">
                    <div className="text-xs font-medium text-zinc-200 truncate">
                      {meta.displayName}
                    </div>
                    <select
                      value={selectedPackId}
                      onChange={(e) =>
                        setRoleMap((prev) => ({
                          ...prev,
                          [meta.role]: e.target.value,
                        }))
                      }
                      className="w-full rounded-md border border-[#2b2b32] bg-[#19191e] px-2 py-1 text-[11px] text-zinc-300 focus:outline-none"
                    >
                      <option value="">Windows Aero Default</option>
                      {packs.map((p) => (
                        <option key={p.pack.id} value={p.pack.id}>
                          {p.pack.name}
                        </option>
                      ))}
                    </select>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}
    </div>
  );
};
