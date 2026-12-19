/**
 * Optional Cloudflare Worker relay for public CursorFlow users to submit
 * feedback directly into your PRIVATE GitHub repo (moadbakouch/CursorFlow-Feedback)
 * without ever shipping a GitHub token inside the app.
 *
 * Deploy free on Cloudflare Workers:
 *   1. Add Secret `GITHUB_TOKEN` (fine-grained PAT with Issues: Read & Write on CursorFlow-Feedback ONLY)
 *   2. Deploy this script and set `FeedbackRelayEndpoint` in RpcDispatcher.cs to your Worker URL.
 */
export default {
  async fetch(request, env) {
    if (request.method !== 'POST') {
      return new Response('Method Not Allowed', { status: 405 });
    }

    const { title, body, category } = await request.json();
    if (!body || typeof body !== 'string' || body.length > 8000) {
      return new Response('Invalid payload', { status: 400 });
    }

    const ghResp = await fetch(
      'https://api.github.com/repos/moadbakouch/CursorFlow-Feedback/issues',
      {
        method: 'POST',
        headers: {
          Authorization: `Bearer ${env.GITHUB_TOKEN}`,
          Accept: 'application/vnd.github+json',
          'User-Agent': 'CursorFlow-Feedback-Relay/1.0',
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({
          title: (title || `[${category || 'Feedback'}] User submission`).slice(0, 140),
          body,
        }),
      }
    );

    if (!ghResp.ok) {
      return new Response('Upstream error', { status: 502 });
    }

    return new Response(JSON.stringify({ ok: true }), {
      headers: { 'Content-Type': 'application/json' },
    });
  },
};
