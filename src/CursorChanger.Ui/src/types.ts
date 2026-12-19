export type CursorRole =
  | 'Arrow'
  | 'Help'
  | 'AppStarting'
  | 'Wait'
  | 'Crosshair'
  | 'IBeam'
  | 'NWPen'
  | 'No'
  | 'SizeNS'
  | 'SizeWE'
  | 'SizeNWSE'
  | 'SizeNESW'
  | 'SizeAll'
  | 'UpArrow'
  | 'Hand'
  | 'Pin'
  | 'Person';

export interface CursorRoleMetadata {
  role: CursorRole;
  registryName: string;
  displayName: string;
  shortLabel: string;
  description: string;
  schemeOrderIndex: number | null;
  isPrimaryPreview: boolean;
}

export interface CursorFrameData {
  dataUrl: string;
  durationMs: number;
}

export interface CursorPreviewData {
  role: CursorRole;
  fileName: string;
  isAnimated: boolean;
  width: number;
  height: number;
  hotspotX: number;
  hotspotY: number;
  frames: CursorFrameData[];
}

export interface CursorPack {
  id: string;
  name: string;
  author: string;
  description: string;
  sourceName: string;
  sourceUrl?: string | null;
  license?: string | null;
  tags: string[];
  isBuiltIn: boolean;
  isFavorite: boolean;
  hasAnimatedCursors: boolean;
  accentColor?: string | null;
  directoryPath: string;
  installedAt: string;
  roleFiles: Partial<Record<CursorRole, string>>;
  customOverrides: Partial<Record<CursorRole, string>>;
}

export interface PackDto {
  pack: CursorPack;
  previews: CursorPreviewData[];
  mappedRoleCount: number;
}

export interface SystemCursorState {
  activePackId?: string | null;
  activeSchemeName: string;
  cursorBaseSize: number;
  hasOriginalBackup: boolean;
  currentPaths: Partial<Record<CursorRole, string>>;
}

export interface StoreProviderInfo {
  id: string;
  name: string;
}

export interface StoreListing {
  id: string;
  providerId: string;
  providerName: string;
  name: string;
  author: string;
  description: string;
  downloadUrl: string;
  pageUrl?: string | null;
  thumbnailUrl?: string | null;
  accentColor?: string | null;
  license?: string | null;
  tags: string[];
  isAnimated: boolean;
  cursorCount?: number | null;
  downloadsCount?: number | null;
  isInstalled: boolean;
  installedPackId?: string | null;
}

export interface StoreSearchResult {
  items: StoreListing[];
  page: number;
  hasMore: boolean;
  warnings: string[];
}

export interface StoreInstallProgress {
  listingId: string;
  stage: string;
  percent: number;
  message: string;
}

export interface AppWindowSettings {
  minimizeToTray: boolean;
  closeToTray: boolean;
}

export interface AppInitPayload {
  roles: CursorRoleMetadata[];
  packs: PackDto[];
  state: SystemCursorState;
  providers: StoreProviderInfo[];
  dataDir: string;
  appSettings?: AppWindowSettings;
}

export interface RecolorOptions {
  mode: 'hsl' | 'duotone';
  hueShiftDeg: number;
  saturationScale: number;
  brightnessScale: number;
  fillHex?: string;
  outlineHex?: string;
}

export interface StudioDesignSpec {
  name: string;
  pointerStyle: 'sharp' | 'rounded' | 'dart' | 'minimal' | 'pixel' | 'crosshair';
  animationStyle: 'ring' | 'orbit' | 'pulse' | 'radar' | 'dots';
  handStyle: 'classic' | 'minimal' | 'ring' | 'target';
  textStyle: 'serif' | 'slim' | 'rounded' | 'bracket';
  crosshairStyle: 'open' | 'dot' | 'brackets' | 'plus';
  fillHex: string;
  outlineHex: string;
  accentHex: string;
  outlineWidth: number;
  scale: number;
  dropShadow: boolean;
  resolution: number;
}
