// The TMC sign-in form (web/play/js/tmcsignin.js), shared by the laptop's TMC mode and the online game: runs it in node with a tiny
// fake of the page's helpers (h, t, btn, icon) and checks
//   - the error codes and their texts (an unknown or timed-out answer reads as "unreachable"; service errors are marked);
//   - the account is cleaned (no spaces) and the form is only sent with both fields filled;
//   - a submit hands the account and password to the caller once, clears the password after every answer,
//     calls onSignedIn on success and shows the error otherwise; a submit that never answers times out.
//   node web/test/tmcsignin-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import { tmcSigninForm, tmcErrorKey, cleanAccount, canSubmit, withTimeout, TMC_ERRORS, TMC_SERVICE_ERRORS } from '../play/js/tmcsignin.js';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

let failures = 0;
const check = (ok, what, got) => { if (!ok) { failures++; console.error('FAIL', what, got !== undefined ? JSON.stringify(got) : ''); } };

// ---- pure helpers
check(tmcErrorKey('badLogin') === 'tmc.err.badLogin', 'badLogin key');
check(tmcErrorKey('whatever') === 'tmc.err.unreachable', 'unknown error reads as unreachable');
check(tmcErrorKey('timeout') === 'tmc.err.unreachable', 'timeout reads as unreachable');
check(TMC_SERVICE_ERRORS.every((e) => TMC_ERRORS.includes(e)), 'service errors are known errors');
check(cleanAccount('  9022 16 ') === '902216', 'account spaces removed', cleanAccount('  9022 16 '));
check(cleanAccount('x'.repeat(300)).length === 128, 'account capped');
check(!canSubmit('', 'pw') && !canSubmit('a', '') && canSubmit(' a ', 'pw') && !canSubmit('a', 'p'.repeat(257)), 'canSubmit');
check((await withTimeout(new Promise(() => { }), 20)).error === 'timeout', 'withTimeout times out');
check((await withTimeout(Promise.resolve({ ok: true }), 1000)).ok === true, 'withTimeout passes an answer through');

// ---- every error code has a text in both languages
const here = path.dirname(fileURLToPath(import.meta.url));
for (const lang of ['en', 'zh-TW']) {
  const dict = JSON.parse(fs.readFileSync(path.join(here, '../play/i18n', lang + '.json'), 'utf8'));
  for (const code of TMC_ERRORS) check(typeof dict[tmcErrorKey(code)] === 'string', `${lang} has ${tmcErrorKey(code)}`);
  for (const k of ['tmc.title', 'tmc.text', 'tmc.account', 'tmc.accountPh', 'tmc.password', 'tmc.passwordPh', 'tmc.go', 'tmc.busy', 'tmc.fine', 'tmc.realName', 'tmc.signedIn', 'tmc.expired'])
    check(typeof dict[k] === 'string', `${lang} has ${k}`);
}

// ---- the form, with a fake DOM
function fakeDeps() {
  const made = {};
  const el = (sel, props, children) => {
    const e = { sel, props: props || {}, children, className: sel.split('.').slice(1).join(' '), value: '', focused: false,
      replaceChildren(...c) { this.children = c; }, focus() { this.focused = true; } };
    made[sel] = e;
    return e;
  };
  const h = (sel, props, ...children) => {
    if (props && (typeof props !== 'object' || Array.isArray(props) || props.sel)) { children.unshift(props); props = {}; }
    return el(sel, props, children);
  };
  const t = (k, args) => k + (args ? JSON.stringify(args) : '');
  const btn = (o) => {
    const b = el('button', { onclick: o.onclick }, [o.label]);
    b.disabled = false; b.label = o.label;
    b.setDisabled = (d) => { b.disabled = !!d; return b; };
    b.setLabel = (s) => { b.label = s; return b; };
    return b;
  };
  const icon = (n) => el('icon.' + n, {}, []);
  return { deps: { h, t, btn, icon }, made };
}
const tick = () => new Promise((r) => setTimeout(r, 0));

{
  const { deps, made } = fakeDeps();
  const calls = [];
  let signedIn = null;
  const form = tmcSigninForm(deps, {
    submit: async (a, p) => { calls.push([a, p]); return p === 'right' ? { ok: true, token: 'tok', name: 'Ben' } : { ok: false, error: p === 'down' ? 'unreachable' : 'badLogin' }; },
    onSignedIn: (r) => { signedIn = r; },
  });
  const acct = made['input.name-input.tmc-account'], pw = made['input.name-input.tmc-password'], send = made['button'], msg = made['div.field-msg.tmc-msg'];
  check(form.el && acct && pw && send && msg, 'form parts');
  check(pw.props.type === 'password' && pw.props.autocomplete === 'current-password', 'password field', pw.props);
  check(acct.props.autocomplete === 'username', 'account field');
  check(send.disabled, 'empty form cannot be sent');
  acct.value = ' 9022 16 '; pw.value = 'wrong';
  pw.props.oninput();
  check(!send.disabled, 'filled form can be sent');
  send.props.onclick();
  check(send.disabled && form.busy(), 'busy while checking');
  send.props.onclick();                                  // a second tap while busy is ignored
  await tick(); await tick();
  check(calls.length === 1 && calls[0][0] === '902216' && calls[0][1] === 'wrong', 'submit got the cleaned account once', calls);
  check(pw.value === '', 'password cleared after the answer');
  check(/invalid/.test(msg.className) && !/service/.test(msg.className), 'bad login shown', msg.className);
  check(JSON.stringify(msg.children).includes('tmc.err.badLogin'), 'bad login text');
  pw.value = 'down';
  pw.props.onkeydown({ key: 'Enter' });
  await tick(); await tick();
  check(/service/.test(msg.className) && JSON.stringify(msg.children).includes('tmc.err.unreachable'), 'service error marked', msg.className);
  pw.value = 'right';
  send.props.onclick();
  await tick(); await tick();
  check(signedIn && signedIn.token === 'tok', 'onSignedIn on success', signedIn);
  check(pw.value === '' && !form.busy(), 'cleared and idle after success');
}

{
  const { deps, made } = fakeDeps();
  const form = tmcSigninForm(deps, { submit: () => new Promise(() => { }), timeoutMs: 20, error: 'expired' });
  const msg = made['div.field-msg.tmc-msg'];
  check(JSON.stringify(msg.children).includes('tmc.expired'), 'starts with the expired note');
  made['input.name-input.tmc-account'].value = 'a'; made['input.name-input.tmc-password'].value = 'b';
  made['button'].props.onclick();
  await new Promise((r) => setTimeout(r, 60));
  check(!form.busy() && JSON.stringify(msg.children).includes('tmc.err.unreachable'), 'no answer: times out as unreachable');
}

{
  // a submit that throws reads as unreachable
  const { deps, made } = fakeDeps();
  tmcSigninForm(deps, { submit: () => { throw new Error('no link'); } });
  made['input.name-input.tmc-account'].value = 'a'; made['input.name-input.tmc-password'].value = 'b';
  made['button'].props.onclick();
  await tick(); await tick();
  check(JSON.stringify(made['div.field-msg.tmc-msg'].children).includes('tmc.err.unreachable'), 'throwing submit reads as unreachable');
}

if (failures) { console.error(`tmcsignin: ${failures} failure(s)`); process.exit(1); }
console.log('tmcsignin: all checks passed');
