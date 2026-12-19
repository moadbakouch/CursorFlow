declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        addEventListener: (type: 'message', listener: (event: MessageEvent) => void) => void;
        removeEventListener: (type: 'message', listener: (event: MessageEvent) => void) => void;
      };
    };
  }
}

type PendingCall = {
  resolve: (val: any) => void;
  reject: (err: Error) => void;
};

type EventHandler = (payload: any) => void;

class NativeBridge {
  private nextId = 1;
  private pending = new Map<string, PendingCall>();
  private listeners = new Map<string, Set<EventHandler>>();
  private initialized = false;

  constructor() {
    this.ensureListener();
  }

  private ensureListener() {
    if (this.initialized) return;
    if (typeof window !== 'undefined' && window.chrome?.webview) {
      this.initialized = true;
      window.chrome.webview.addEventListener('message', (ev: MessageEvent) => {
        const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
        if (!msg) return;

        if (msg.type === 'event' && typeof msg.event === 'string') {
          const set = this.listeners.get(msg.event);
          if (set) {
            set.forEach((fn) => fn(msg.data));
          }
          return;
        }

        if (msg.id && this.pending.has(msg.id)) {
          const entry = this.pending.get(msg.id)!;
          this.pending.delete(msg.id);
          if (msg.ok) {
            entry.resolve(msg.result);
          } else {
            entry.reject(new Error(msg.error || 'Unknown backend error'));
          }
        }
      });
    }
  }

  get isNativeWebView(): boolean {
    return Boolean(typeof window !== 'undefined' && window.chrome?.webview);
  }

  invoke<T = any>(method: string, params: Record<string, unknown> = {}): Promise<T> {
    this.ensureListener();

    if (!this.isNativeWebView) {
      return Promise.reject(new Error('Native WebView2 host is not connected. Launch CursorChanger.App.exe.'));
    }

    const id = `rpc-${this.nextId++}`;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      window.chrome!.webview!.postMessage(JSON.stringify({ id, method, params }));
    });
  }

  on<T = any>(eventName: string, handler: (payload: T) => void): () => void {
    this.ensureListener();
    if (!this.listeners.has(eventName)) {
      this.listeners.set(eventName, new Set());
    }
    const set = this.listeners.get(eventName)!;
    set.add(handler);
    return () => {
      set.delete(handler);
    };
  }
}

export const bridge = new NativeBridge();
