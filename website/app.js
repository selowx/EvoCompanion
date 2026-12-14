(() => {
  'use strict';

  // Accessible tabs with keyboard navigation and hidden="until-found" beforematch sync
  const tabRoots = document.querySelectorAll('[data-tabs]');
  for (const root of tabRoots) {
    const tabs = Array.from(root.querySelectorAll('[role="tab"]'));
    const panels = Array.from(root.querySelectorAll('[role="tabpanel"]'));

    const activate = (targetTab, moveFocus) => {
      const targetId = targetTab.id;
      for (const tab of tabs) {
        const selected = tab === targetTab;
        tab.setAttribute('aria-selected', selected ? 'true' : 'false');
        tab.tabIndex = selected ? 0 : -1;
      }

      for (const panel of panels) {
        const match = panel.getAttribute('aria-labelledby') === targetId;
        if (match) {
          panel.removeAttribute('hidden');
          panel.tabIndex = 0;
        } else {
          panel.setAttribute('hidden', 'until-found');
          panel.removeAttribute('tabindex');
        }
      }

      targetTab.scrollIntoView({ block: 'nearest', inline: 'nearest' });
      if (moveFocus) {
        targetTab.focus();
      }
    };

    for (let i = 0; i < tabs.length; i++) {
      const tab = tabs[i];
      tab.addEventListener('click', () => activate(tab, false));
      tab.addEventListener('keydown', (ev) => {
        let next = -1;
        if (ev.key === 'ArrowRight') next = (i + 1) % tabs.length;
        else if (ev.key === 'ArrowLeft') next = (i - 1 + tabs.length) % tabs.length;
        else if (ev.key === 'Home') next = 0;
        else if (ev.key === 'End') next = tabs.length - 1;

        if (next >= 0) {
          ev.preventDefault();
          activate(tabs[next], true);
        }
      });
    }

    for (const panel of panels) {
      panel.addEventListener('beforematch', () => {
        const ownerId = panel.getAttribute('aria-labelledby');
        const ownerTab = tabs.find((t) => t.id === ownerId);
        if (ownerTab) {
          activate(ownerTab, false);
        }
      });
    }
  }

  // Optional enhancement: resolve latest GitHub release tag & direct zip link (fails silently offline)
  const tagEl = document.getElementById('release-tag');
  const dlBtn = document.getElementById('download-btn');
  if (tagEl && dlBtn) {
    fetch('https://api.github.com/repos/selowx/EvoCompanion/releases?per_page=1', {
      headers: { Accept: 'application/vnd.github+json' }
    })
      .then((res) => (res.ok ? res.json() : null))
      .then((releases) => {
        if (!Array.isArray(releases) || releases.length === 0) return;
        const latest = releases[0];
        if (latest && typeof latest.tag_name === 'string') {
          tagEl.textContent = latest.tag_name;
          const zipAsset = Array.isArray(latest.assets)
            ? latest.assets.find((a) => typeof a.name === 'string' && a.name.endsWith('.zip'))
            : null;
          if (zipAsset && typeof zipAsset.browser_download_url === 'string') {
            dlBtn.href = zipAsset.browser_download_url;
          } else if (typeof latest.html_url === 'string') {
            dlBtn.href = latest.html_url;
          }
        }
      })
      .catch(() => {
        // Keep static fallback URL & v0.1.0 label
      });
  }
})();
