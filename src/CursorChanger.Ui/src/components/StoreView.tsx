import React, { useEffect, useState } from 'react';
import {
  AlertTriangle,
  Check,
  Download,
  ExternalLink,
  Loader2,
  Moon,
  RefreshCw,
  Search,
  Sun,
  X,
} from 'lucide-react';
import { bridge } from '../api/bridge';
import type {
  StoreInstallProgress,
  StoreListing,
  StoreProviderInfo,
  StoreSearchResult,
} from '../types';

interface Props {
  providers: StoreProviderInfo[];
  installedPackIds: Set<string>;
  activePackId?: string | null;
  progressMap: Record<string, StoreInstallProgress>;
  onInstallListing: (listing: StoreListing, applyImmediately: boolean) => Promise<void>;
  onApplyInstalledPack: (packId: string) => void;
  onOpenExternalUrl: (url: string) => void;
}

const CATEGORIES = [
  'All',
  'Anime',
  'Animated',
  'Genshin',
  'Miku',
  'Sanrio',
  'Gaming',
  'Minimal',
  'macOS',
  'Dark',
  'Light',
];

export const StoreView: React.FC<Props> = ({
  providers,
  installedPackIds,
  activePackId,
  progressMap,
  onInstallListing,
  onApplyInstalledPack,
  onOpenExternalUrl,
}) => {
  const [providerId, setProviderId] = useState<string>('all');
  const [category, setCategory] = useState<string>('All');
  const [searchInput, setSearchInput] = useState<string>('');
  const [appliedSearch, setAppliedSearch] = useState<string>('');
  const [lightGrid, setLightGrid] = useState<boolean>(false);
  const [page, setPage] = useState<number>(1);
  const [hasMore, setHasMore] = useState<boolean>(false);
  const [loading, setLoading] = useState<boolean>(false);
  const [loadingMore, setLoadingMore] = useState<boolean>(false);
  const [items, setItems] = useState<StoreListing[]>([]);
  const [warnings, setWarnings] = useState<string[]>([]);
  const [busyIds, setBusyIds] = useState<Set<string>>(new Set());

  const fetchStore = async (pId: string, cat: string, q: string, targetPage: number, append: boolean) => {
    if (append) setLoadingMore(true);
    else setLoading(true);

    try {
      const res = await bridge.invoke<StoreSearchResult>('store.search', {
        providerId: pId,
        category: cat,
        searchText: q,
        page: targetPage,
      });
      const incoming = res.items || [];
      setItems((prev) => {
        if (!append) return incoming;
        const existing = new Set(prev.map((x) => x.id));
        return [...prev, ...incoming.filter((x) => !existing.has(x.id))];
      });
      setPage(targetPage);
      setHasMore(Boolean(res.hasMore && incoming.length > 0));
      setWarnings(res.warnings || []);
    } catch (err: any) {
      setWarnings([err?.message || 'Failed to query remote cursor store.']);
    } finally {
      setLoading(false);
      setLoadingMore(false);
    }
  };

  // Live debounced search as user types
  useEffect(() => {
    const trimmed = searchInput.trim();
    if (trimmed === appliedSearch) return;
    const t = window.setTimeout(() => {
      setAppliedSearch(trimmed);
    }, 380);
    return () => window.clearTimeout(t);
  }, [searchInput, appliedSearch]);

  useEffect(() => {
    fetchStore(providerId, category, appliedSearch, 1, false);
  }, [providerId, category, appliedSearch]);

  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setAppliedSearch(searchInput.trim());
  };

  const handleInstall = async (listing: StoreListing, applyNow: boolean) => {
    setBusyIds((prev) => new Set(prev).add(listing.id));
    try {
      await onInstallListing(listing, applyNow);
    } finally {
      setBusyIds((prev) => {
        const next = new Set(prev);
        next.delete(listing.id);
        return next;
      });
    }
  };

  return (
    <div className="flex flex-col gap-4">
      {/* Search & Filter Bar */}
      <div className="rounded-xl border border-[#27272b] bg-[#161619] p-4 space-y-3.5">
        <div className="flex flex-col md:flex-row md:items-center justify-between gap-3">
          <div className="flex items-center gap-1.5 flex-wrap">
            <button
              type="button"
              onClick={() => setProviderId('all')}
              className={`rounded-lg px-3 py-1.5 text-xs font-medium transition cursor-pointer ${
                providerId === 'all'
                  ? 'bg-[#f4f4f5] text-[#09090b] font-semibold'
                  : 'bg-[#1e1e23] text-zinc-400 hover:text-zinc-200 border border-[#2a2a31]'
              }`}
            >
              All Sources
            </button>
            {providers.map((p) => (
              <button
                key={p.id}
                type="button"
                onClick={() => setProviderId(p.id)}
                className={`rounded-lg px-3 py-1.5 text-xs font-medium transition cursor-pointer ${
                  providerId === p.id
                    ? 'bg-[#f4f4f5] text-[#09090b] font-semibold'
                    : 'bg-[#1e1e23] text-zinc-400 hover:text-zinc-200 border border-[#2a2a31]'
                }`}
              >
                {p.name}
              </button>
            ))}
          </div>

          <form onSubmit={handleSearchSubmit} className="flex items-center gap-2 w-full md:w-96">
            <div className="relative flex-1">
              <Search className="w-3.5 h-3.5 text-zinc-500 absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Search Bibata, macOS, neon, anime..."
                className="w-full rounded-lg border border-[#2c2c34] bg-[#101013] pl-8 pr-7 py-1.5 text-xs text-zinc-100 placeholder:text-zinc-600 focus:border-zinc-400 focus:outline-none"
              />
              {searchInput && (
                <button
                  type="button"
                  onClick={() => {
                    setSearchInput('');
                    setAppliedSearch('');
                  }}
                  title="Clear search"
                  className="absolute right-2 top-1/2 -translate-y-1/2 text-zinc-500 hover:text-zinc-200 cursor-pointer"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
            <button
              type="submit"
              className="rounded-lg bg-[#26262e] hover:bg-[#32323c] px-3 py-1.5 text-xs font-medium text-zinc-100 transition cursor-pointer"
            >
              Search
            </button>
            <button
              type="button"
              onClick={() => setLightGrid((v) => !v)}
              title="Toggle light/dark preview backdrop"
              className="p-1.5 rounded-lg border border-[#2a2a31] bg-[#1b1b20] hover:bg-[#26262d] text-zinc-400 hover:text-zinc-200 cursor-pointer"
            >
              {lightGrid ? <Moon className="w-3.5 h-3.5" /> : <Sun className="w-3.5 h-3.5" />}
            </button>
            <button
              type="button"
              onClick={() => fetchStore(providerId, category, appliedSearch, 1, false)}
              disabled={loading}
              title="Refresh store"
              className="p-1.5 rounded-lg border border-[#2a2a31] bg-[#1b1b20] hover:bg-[#26262d] text-zinc-400 hover:text-zinc-200 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            </button>
          </form>
        </div>

        <div className="flex items-center justify-between gap-2 flex-wrap pt-1 border-t border-[#222227]">
          <div className="flex items-center gap-1.5 flex-wrap">
            {CATEGORIES.map((cat) => (
              <button
                key={cat}
                type="button"
                onClick={() => setCategory(cat)}
                className={`rounded-md px-2.5 py-1 text-[11px] font-medium transition cursor-pointer ${
                  category === cat
                    ? 'bg-[#2a2a33] text-zinc-100'
                    : 'text-zinc-500 hover:text-zinc-300'
                }`}
              >
                {cat}
              </button>
            ))}
          </div>

          <div className="flex items-center gap-2 text-[11px] text-zinc-500">
            <span>{items.length} results</span>
            {(category !== 'All' || appliedSearch || providerId !== 'all') && (
              <button
                type="button"
                onClick={() => {
                  setProviderId('all');
                  setCategory('All');
                  setSearchInput('');
                  setAppliedSearch('');
                }}
                className="text-zinc-300 hover:text-white underline cursor-pointer"
              >
                Reset filters
              </button>
            )}
          </div>
        </div>
      </div>

      {warnings.length > 0 && (
        <div className="rounded-lg border border-amber-500/25 bg-amber-500/5 px-3.5 py-2.5 text-xs text-amber-200/90 flex items-start gap-2">
          <AlertTriangle className="w-4 h-4 text-amber-400 shrink-0 mt-0.5" />
          <div className="space-y-0.5">
            {warnings.map((w, idx) => (
              <div key={idx}>{w}</div>
            ))}
          </div>
        </div>
      )}

      {loading ? (
        <div className="py-20 flex flex-col items-center justify-center gap-2.5 text-zinc-500">
          <Loader2 className="w-6 h-6 animate-spin text-zinc-300" />
          <span className="text-xs">Loading cursor packs...</span>
        </div>
      ) : items.length === 0 ? (
        <div className="py-16 text-center rounded-xl border border-dashed border-[#2a2a31] text-zinc-500 text-xs">
          No cursor packs matched your filter.
        </div>
      ) : (
        <>
          <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-3.5">
            {items.map((item) => {
              const prog = progressMap[item.id];
              const isBusy = busyIds.has(item.id);
              const localId =
                item.installedPackId || (installedPackIds.has(item.id) ? item.id : null);
              const isInstalled = Boolean(localId && installedPackIds.has(localId));
              const isCurrentlyActive = Boolean(localId && activePackId === localId);

              return (
                <div
                  key={item.id}
                  className="flex flex-col rounded-xl border border-[#27272b] bg-[#161619] hover:border-[#373740] transition p-4 gap-3"
                >
                  {/* Header */}
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="flex items-center gap-1.5">
                        <h3 className="font-semibold text-zinc-100 text-sm truncate">
                          {item.name}
                        </h3>
                        {item.isAnimated && (
                          <span className="shrink-0 rounded bg-[#25252d] border border-[#353540] px-1.5 py-0.5 text-[9px] font-mono text-zinc-300">
                            ANIMATED
                          </span>
                        )}
                      </div>
                      <p className="text-[11px] text-zinc-500 truncate mt-0.5">
                        {item.author} · {item.providerName}
                        {item.downloadsCount ? ` · ${item.downloadsCount.toLocaleString()} dl` : ''}
                      </p>
                    </div>

                    {item.pageUrl && (
                      <button
                        type="button"
                        onClick={() => onOpenExternalUrl(item.pageUrl!)}
                        title="Open source page"
                        className="p-1 text-zinc-600 hover:text-zinc-300 cursor-pointer shrink-0"
                      >
                        <ExternalLink className="w-3.5 h-3.5" />
                      </button>
                    )}
                  </div>

                  {/* Full-width Multi-Cursor / Animated GIF Preview Stage */}
                  <div
                    className={`${
                      lightGrid ? 'checker-light' : 'checker-dark'
                    } w-full h-28 rounded-lg border border-[#27272d] flex items-center justify-center p-2 overflow-hidden`}
                  >
                    {item.thumbnailUrl ? (
                      <img
                        src={item.thumbnailUrl}
                        alt={item.name}
                        className="max-h-24 max-w-full object-contain rounded drop-shadow-[0_2px_6px_rgba(0,0,0,0.45)]"
                        loading="lazy"
                      />
                    ) : (
                      <span className="text-[11px] text-zinc-500">Preview unavailable</span>
                    )}
                  </div>

                  <p className="text-xs text-zinc-400 line-clamp-2 leading-relaxed">
                    {item.description}
                  </p>

                  {isBusy && prog && (
                    <div className="rounded-lg bg-[#111114] border border-[#27272d] p-2.5 space-y-1.5">
                      <div className="flex items-center justify-between text-[11px]">
                        <span className="text-zinc-300 truncate">{prog.message}</span>
                        <span className="text-zinc-500 font-mono">{prog.percent}%</span>
                      </div>
                      <div className="h-1 w-full rounded-full bg-[#24242a] overflow-hidden">
                        <div
                          className="h-full bg-zinc-200 transition-all duration-200"
                          style={{ width: `${prog.percent}%` }}
                        />
                      </div>
                    </div>
                  )}

                  <div className="mt-auto pt-1 flex items-center gap-1.5">
                    {isInstalled && localId ? (
                      <button
                        type="button"
                        onClick={() => onApplyInstalledPack(localId)}
                        className={`flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg px-3 py-2 text-xs font-semibold transition cursor-pointer ${
                          isCurrentlyActive
                            ? 'bg-[#25252c] text-zinc-100 border border-[#3a3a44]'
                            : 'bg-[#f4f4f5] hover:bg-white text-[#09090b]'
                        }`}
                      >
                        {isCurrentlyActive ? (
                          <>
                            <Check className="w-3.5 h-3.5 text-emerald-400" /> Active
                          </>
                        ) : (
                          'Use Installed Pack'
                        )}
                      </button>
                    ) : (
                      <>
                        <button
                          type="button"
                          disabled={isBusy}
                          onClick={() => handleInstall(item, true)}
                          className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white disabled:opacity-50 px-3 py-2 text-xs font-semibold text-[#09090b] transition cursor-pointer"
                        >
                          {isBusy ? (
                            <>
                              <Loader2 className="w-3.5 h-3.5 animate-spin" /> Installing...
                            </>
                          ) : (
                            'Install & Use'
                          )}
                        </button>
                        <button
                          type="button"
                          disabled={isBusy}
                          onClick={() => handleInstall(item, false)}
                          title="Download to My Library without switching"
                          className="inline-flex items-center justify-center rounded-lg border border-[#2b2b32] bg-[#1e1e23] hover:bg-[#282830] disabled:opacity-50 p-2 text-zinc-300 transition cursor-pointer"
                        >
                          <Download className="w-3.5 h-3.5" />
                        </button>
                      </>
                    )}
                  </div>
                </div>
              );
            })}
          </div>

          {hasMore && (
            <div className="flex justify-center pt-2">
              <button
                type="button"
                disabled={loadingMore}
                onClick={() => fetchStore(providerId, category, appliedSearch, page + 1, true)}
                className="inline-flex items-center gap-2 rounded-lg border border-[#2c2c34] bg-[#1a1a1f] hover:bg-[#24242b] px-5 py-2 text-xs font-medium text-zinc-200 transition cursor-pointer disabled:opacity-50"
              >
                {loadingMore && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                Load More Packs
              </button>
            </div>
          )}
        </>
      )}
    </div>
  );
};
