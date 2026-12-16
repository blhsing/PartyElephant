// Party Elephant phone page: the TMC sign-in form (employee ID or e-mail plus password), shared by the party laptop's TMC mode
// (screens-join.js: the laptop server checks it through the online service) and the online game (web/play/js/online/: POST
// api/online/auth/signin). docs/TMC_LAPTOP_MODE.md.
//
// No imports: the page's helpers come in as `deps` ({ h, t, btn, icon }), so this file also loads in node for the tests
// (web/test/tmcsignin-test.mjs). The caller decides where the account goes:
//
//   const form = tmcSigninForm({ h, t, btn, icon }, {
//     submit: (account, password) => Promise<{ ok, name?, error? }>,   // error: one of TMC_ERRORS
//     onSignedIn: (result) => { ... },
//     error: 'expired',                                                 // optional message to start with
//   });
//   parent.append(form.el);
//
// The password is never stored and never logged; the field is cleared after every answer.

/** Error codes the form explains (anything else reads as "unreachable"). */
export const TMC_ERRORS = Object.freeze(['badLogin', 'unreachable', 'notConfigured', 'hostKey', 'throttled', 'invalid', 'busy', 'off', 'expired', 'timeout']);
/** Errors that mean "sign-in cannot work right now": the text tells the player to ask the host to switch TMC sign-in off. */
export const TMC_SERVICE_ERRORS = Object.freeze(['unreachable', 'notConfigured', 'hostKey', 'timeout']);
export const MAX_ACCOUNT = 128, MAX_PASSWORD = 256;

/** i18n key of an error code. */
export function tmcErrorKey(code) {
  const c = TMC_ERRORS.includes(code) ? code : 'unreachable';
  return 'tmc.err.' + (c === 'timeout' ? 'unreachable' : c);
}

/** The account as sent: trimmed, inner spaces removed (an employee ID or an e-mail never has spaces). */
export function cleanAccount(s) {
  return String(s || '').replace(/\s+/g, '').slice(0, MAX_ACCOUNT);
}

/** The form may be sent: both fields filled, within the limits. */
export function canSubmit(account, password) {
  const a = cleanAccount(account);
  const p = String(password || '');
  return a.length > 0 && p.length > 0 && p.length <= MAX_PASSWORD;
}

/** A promise that settles with { ok:false, error:'timeout' } when `p` takes longer than `ms`. */
export function withTimeout(p, ms) {
  let timer;
  return Promise.race([
    Promise.resolve(p).finally(() => clearTimeout(timer)),
    new Promise((resolve) => { timer = setTimeout(() => resolve({ ok: false, error: 'timeout' }), ms); }),
  ]);
}

/** Builds the form. Returns { el, setError(code|null), busy(), focus() }. */
export function tmcSigninForm(deps, opts = {}) {
  const { h, t, btn, icon } = deps;
  const timeoutMs = opts.timeoutMs || 20000;
  let busy = false;
  const account = h('input.name-input.tmc-account', {
    type: 'text', name: 'username', autocomplete: 'username', inputMode: 'email', autocapitalize: 'none', spellcheck: false,
    maxLength: MAX_ACCOUNT, placeholder: t('tmc.accountPh'), 'aria-label': t('tmc.account'), enterKeyHint: 'next',
    oninput: refresh, onkeydown: (e) => { if (e.key === 'Enter' && !e.isComposing) password.focus(); },
  });
  const password = h('input.name-input.tmc-password', {
    type: 'password', name: 'password', autocomplete: 'current-password', maxLength: MAX_PASSWORD, placeholder: t('tmc.passwordPh'),
    'aria-label': t('tmc.password'), enterKeyHint: 'go',
    oninput: refresh, onkeydown: (e) => { if (e.key === 'Enter' && !e.isComposing) go(); },
  });
  const msg = h('div.field-msg.tmc-msg', { 'aria-live': 'polite' });
  const send = btn({ label: t('tmc.go'), kind: 'green', icon: 'check', onclick: go });
  const el = h('form.tmc-form', { onsubmit: (e) => { e.preventDefault(); go(); } },
    h('label.tmc-label', t('tmc.account')), account,
    h('label.tmc-label', t('tmc.password')), password,
    msg, send,
    h('p.fine.tmc-fine', icon ? icon('lock') : null, t('tmc.fine')));

  function setError(code) {
    if (!code) { msg.className = 'field-msg tmc-msg'; msg.replaceChildren(); return; }
    msg.className = 'field-msg tmc-msg invalid' + (TMC_SERVICE_ERRORS.includes(code) ? ' service' : '');
    msg.replaceChildren(...[icon ? icon('close') : null, h('span', t(code === 'expired' ? 'tmc.expired' : tmcErrorKey(code)))].filter(Boolean));
  }
  function refresh() {
    send.setDisabled(busy || !canSubmit(account.value, password.value));
    send.setLabel(t(busy ? 'tmc.busy' : 'tmc.go'));
  }
  async function go() {
    if (busy || !canSubmit(account.value, password.value)) return;
    busy = true; setError(null); refresh();
    let r;
    try { r = await withTimeout(opts.submit(cleanAccount(account.value), password.value), timeoutMs); }
    catch { r = { ok: false, error: 'unreachable' }; }
    busy = false;
    password.value = '';
    if (r && r.ok) { opts.onSignedIn && opts.onSignedIn(r); }
    else setError((r && r.error) || 'unreachable');
    refresh();
  }
  if (opts.error) setError(opts.error);
  refresh();
  return { el, setError, busy: () => busy, focus: () => account.focus() };
}
