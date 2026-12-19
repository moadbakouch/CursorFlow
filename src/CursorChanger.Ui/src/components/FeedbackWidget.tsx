import React, { useState } from 'react';
import { Check, Loader2, MessageSquarePlus, Send, X } from 'lucide-react';
import { bridge } from '../api/bridge';

interface Props {
  onToast: (kind: 'success' | 'error' | 'info', message: string) => void;
}

const CATEGORIES = ['Suggestion', 'Bug Report', 'Cursor Request', 'Other'] as const;

export const FeedbackWidget: React.FC<Props> = ({ onToast }) => {
  const [open, setOpen] = useState(false);
  const [category, setCategory] = useState<(typeof CATEGORIES)[number]>('Suggestion');
  const [title, setTitle] = useState('');
  const [message, setMessage] = useState('');
  const [includeDiagnostics, setIncludeDiagnostics] = useState(true);
  const [sending, setSending] = useState(false);
  const [sentDone, setSentDone] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!message.trim()) return;

    setSending(true);
    try {
      const res = await bridge.invoke<{ mode: string; message: string; url?: string }>(
        'feedback.submit',
        {
          category,
          title: title.trim(),
          message: message.trim(),
          includeDiagnostics,
        }
      );
      setSentDone(true);
      onToast('success', res.message || 'Feedback sent!');
      window.setTimeout(() => {
        setSentDone(false);
        setTitle('');
        setMessage('');
        setOpen(false);
      }, 1100);
    } catch (err: any) {
      onToast('error', err?.message || 'Could not send feedback.');
    } finally {
      setSending(false);
    }
  };

  return (
    <div className="fixed bottom-4 right-4 z-40 flex flex-col items-end gap-2.5">
      {/* Slide-up Feedback & Suggestions Card */}
      {open && (
        <div className="w-80 sm:w-96 rounded-xl border border-[#2c2c34] bg-[#161619] shadow-2xl overflow-hidden">
          <div className="flex items-center justify-between px-4 py-3 border-b border-[#242429] bg-[#131316]">
            <div>
              <h3 className="text-xs font-semibold text-zinc-100">
                Feedback &amp; Suggestions
              </h3>
              <p className="text-[10px] text-zinc-500">
                Sent directly to the private CursorFlow inbox
              </p>
            </div>
            <button
              type="button"
              onClick={() => setOpen(false)}
              className="p-1 rounded-md text-zinc-500 hover:text-zinc-200 hover:bg-[#232329] cursor-pointer"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>

          <form onSubmit={handleSubmit} className="p-4 space-y-3">
            {/* Category Pills */}
            <div className="grid grid-cols-2 gap-1.5">
              {CATEGORIES.map((cat) => (
                <button
                  key={cat}
                  type="button"
                  onClick={() => setCategory(cat)}
                  className={`rounded-md border px-2.5 py-1.5 text-[11px] font-medium transition cursor-pointer ${
                    category === cat
                      ? 'border-zinc-200 bg-[#f4f4f5] text-[#09090b] font-semibold'
                      : 'border-[#292930] bg-[#111114] text-zinc-400 hover:text-zinc-200'
                  }`}
                >
                  {cat}
                </button>
              ))}
            </div>

            <input
              type="text"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder="Short summary (optional)"
              className="w-full rounded-lg border border-[#2b2b33] bg-[#101013] px-3 py-2 text-xs text-zinc-100 placeholder:text-zinc-600 focus:border-zinc-400 focus:outline-none"
            />

            <textarea
              rows={4}
              required
              value={message}
              onChange={(e) => setMessage(e.target.value)}
              placeholder="Describe a bug, feature idea, or cursor pack you'd like to see..."
              className="w-full resize-none rounded-lg border border-[#2b2b33] bg-[#101013] px-3 py-2 text-xs text-zinc-100 placeholder:text-zinc-600 focus:border-zinc-400 focus:outline-none"
            />

            <label className="flex items-center gap-2 text-[11px] text-zinc-400 cursor-pointer">
              <input
                type="checkbox"
                checked={includeDiagnostics}
                onChange={(e) => setIncludeDiagnostics(e.target.checked)}
                className="accent-zinc-200"
              />
              Include app version &amp; active cursor info
            </label>

            <button
              type="submit"
              disabled={sending || sentDone || !message.trim()}
              className="w-full inline-flex items-center justify-center gap-1.5 rounded-lg bg-[#f4f4f5] hover:bg-white disabled:opacity-60 px-4 py-2 text-xs font-semibold text-[#09090b] transition cursor-pointer"
            >
              {sentDone ? (
                <>
                  <Check className="w-3.5 h-3.5 text-emerald-700" /> Sent!
                </>
              ) : sending ? (
                <>
                  <Loader2 className="w-3.5 h-3.5 animate-spin" /> Sending...
                </>
              ) : (
                <>
                  <Send className="w-3.5 h-3.5" /> Send Privately
                </>
              )}
            </button>
          </form>
        </div>
      )}

      {/* Floating Bottom-Right Feedback Trigger Pill (Epic-style) */}
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        className={`inline-flex items-center gap-2 rounded-full border px-3.5 py-2 text-xs font-medium shadow-lg backdrop-blur-md transition cursor-pointer ${
          open
            ? 'border-zinc-400 bg-[#25252d] text-white'
            : 'border-[#2e2e36] bg-[#18181d]/95 hover:bg-[#222229] hover:border-[#42424d] text-zinc-200'
        }`}
      >
        <MessageSquarePlus className="w-3.5 h-3.5 text-zinc-300" />
        <span>Feedback</span>
      </button>
    </div>
  );
};
