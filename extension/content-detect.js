// extension/content-detect.js
//
// Runs on every http(s) page (see manifest.json's content_scripts) so it
// can notice when you submit an ordinary login form, and offer to save
// (or update) it in Burn Locker — without you having to open the
// extension and do it by hand.
//
// Deliberately kept simple and self-contained: no imports, no access to
// the vault or its crypto. It only ever reads the page's OWN form fields
// and hands off what it captures to the background service worker, which
// owns every vault/crypto operation from here. That split matters for
// trust — a content script runs inside the page it's injected into, a
// less trusted context than the extension's own background/popup pages,
// so it should never itself hold decrypted vault data or a working key.
//
// It also NEVER asks for your master password inside the page — see
// background.js's comment on why that only ever happens in the popup.

(() => {
  const PASSWORD_SELECTOR = 'input[type="password"]';
  let lastCaptureKey = null; // dedupe rapid/duplicate submit events for the same credentials
  let currentBanner = null;

  /**
   * Picks which password field is the one worth capturing. A plain login
   * form only has one. A change-password form usually has "current
   * password" FIRST and "new password" (the one worth saving) after it —
   * so this prefers a field explicitly marked autocomplete="new-password"
   * (a standard hint many sites set), and otherwise falls back to the
   * LAST non-empty password field rather than the first, since that's
   * right far more often than "always take the first one" would be.
   */
  function pickPasswordField(form) {
    const fields = [...form.querySelectorAll(PASSWORD_SELECTOR)].filter((f) => f.value);
    if (fields.length === 0) return null;
    const marked = fields.find((f) => f.autocomplete === 'new-password');
    return marked || fields[fields.length - 1];
  }

  function findUsernameField(form, passwordField) {
    const candidates = form.querySelectorAll('input[type="text"], input[type="email"], input:not([type])');
    for (const candidate of candidates) {
      if (candidate.compareDocumentPosition(passwordField) & Node.DOCUMENT_POSITION_FOLLOWING) {
        return candidate;
      }
    }
    return null;
  }

  function handleSubmit(e) {
    const form = e.target;
    if (!(form instanceof HTMLFormElement)) return;

    const passwordField = pickPasswordField(form);
    if (!passwordField) return;

    const usernameField = findUsernameField(form, passwordField);
    const capture = {
      hostname: location.hostname.replace(/^www\./, ''),
      username: usernameField ? usernameField.value : '',
      password: passwordField.value,
    };

    // A site's own JS can sometimes dispatch more than one submit event
    // for the same attempt — this skips showing a second banner for what
    // is very likely the identical credentials.
    const dedupeKey = `${capture.hostname}\u0000${capture.username}\u0000${capture.password.length}`;
    if (dedupeKey === lastCaptureKey) return;
    lastCaptureKey = dedupeKey;

    chrome.runtime.sendMessage({ type: 'CHECK_LOGIN_CAPTURE', payload: capture }, (response) => {
      if (chrome.runtime.lastError || !response || !response.show) return;
      showBanner(capture, response);
    });
  }

  document.addEventListener('submit', handleSubmit, true);

  function removeBanner() {
    if (currentBanner) {
      currentBanner.remove();
      currentBanner = null;
    }
  }

  function showBanner(capture, response) {
    removeBanner(); // only one at a time

    const host = document.createElement('div');
    host.style.all = 'initial'; // stop the page's own CSS (font/color inherit across a shadow boundary) from leaking in
    // "closed" mode: the page's own JS can't reach into this shadow root
    // and tamper with the banner or read what it's about to send.
    const shadow = host.attachShadow({ mode: 'closed' });

    const style = document.createElement('style');
    style.textContent = `
      .banner {
        position: fixed;
        top: 16px;
        right: 16px;
        z-index: 2147483647;
        width: 300px;
        background: #ffffff;
        color: #1a1a1a;
        border: 1px solid #ccc;
        border-radius: 10px;
        box-shadow: 0 4px 16px rgba(0,0,0,0.2);
        padding: 14px;
        font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif;
        font-size: 13px;
        line-height: 1.4;
      }
      .brand { font-weight: 600; font-size: 12px; color: #8b5a82; margin-bottom: 6px; }
      .msg { margin-bottom: 10px; }
      .row { display: flex; gap: 8px; justify-content: flex-end; flex-wrap: wrap; }
      button {
        font-size: 12px;
        padding: 6px 10px;
        border-radius: 6px;
        border: 1px solid #ccc;
        background: white;
        cursor: pointer;
      }
      button.primary { background: #6e4568; border-color: #6e4568; color: white; }
      button.link { border: none; background: none; color: #666; text-decoration: underline; padding: 6px 4px; }
    `;
    shadow.appendChild(style);

    const banner = document.createElement('div');
    banner.className = 'banner';

    const brand = document.createElement('div');
    brand.className = 'brand';
    brand.textContent = 'Burn Locker';
    banner.appendChild(brand);

    const msg = document.createElement('div');
    msg.className = 'msg';
    banner.appendChild(msg);

    const row = document.createElement('div');
    row.className = 'row';

    const neverBtn = document.createElement('button');
    neverBtn.className = 'link';
    neverBtn.textContent = 'Never for this site';
    neverBtn.addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'NEVER_SAVE_HOST', hostname: capture.hostname });
      removeBanner();
    });

    if (response.mode === 'locked') {
      msg.textContent = `New login for ${capture.hostname} — open Burn Locker and unlock it to save this.`;
      const okBtn = document.createElement('button');
      okBtn.textContent = 'Got it';
      okBtn.addEventListener('click', removeBanner);
      row.appendChild(neverBtn);
      row.appendChild(okBtn);
    } else {
      msg.textContent =
        response.mode === 'update'
          ? `Update the saved password for ${response.existingTitle || capture.hostname}?`
          : `Save this login for ${capture.hostname}?`;

      const notNowBtn = document.createElement('button');
      notNowBtn.textContent = 'Not now';
      notNowBtn.addEventListener('click', removeBanner);

      const saveBtn = document.createElement('button');
      saveBtn.className = 'primary';
      saveBtn.textContent = response.mode === 'update' ? 'Update' : 'Save';
      saveBtn.addEventListener('click', () => {
        saveBtn.disabled = true;
        saveBtn.textContent = 'Saving…';
        chrome.runtime.sendMessage(
          { type: 'SAVE_LOGIN_CAPTURE', payload: capture, entryId: response.entryId },
          (saveResponse) => {
            if (chrome.runtime.lastError || !saveResponse || !saveResponse.ok) {
              msg.textContent = 'Could not save — open Burn Locker to try from there.';
              row.replaceChildren();
              const okBtn = document.createElement('button');
              okBtn.textContent = 'Got it';
              okBtn.addEventListener('click', removeBanner);
              row.appendChild(okBtn);
              return;
            }
            msg.textContent = 'Saved.';
            row.replaceChildren();
            setTimeout(removeBanner, 1200);
          }
        );
      });

      row.appendChild(neverBtn);
      row.appendChild(notNowBtn);
      row.appendChild(saveBtn);
    }

    banner.appendChild(row);
    shadow.appendChild(banner);
    document.documentElement.appendChild(host);
    currentBanner = host;

    setTimeout(removeBanner, 20000); // don't linger forever if it's just ignored
  }
})();
