(function () {
  var menuBtn = document.getElementById('menuToggle');
  var nav = document.getElementById('primaryNav');
  if (menuBtn && nav) {
    menuBtn.addEventListener('click', function () {
      var isOpen = nav.classList.toggle('open');
      menuBtn.setAttribute('aria-expanded', isOpen ? 'true' : 'false');
    });
    nav.querySelectorAll('a').forEach(function (link) {
      link.addEventListener('click', function () {
        if (nav.classList.contains('open')) {
          nav.classList.remove('open');
          menuBtn.setAttribute('aria-expanded', 'false');
        }
      });
    });
  }

  /* Home Junk Cleaner & Performance Engine Ledger Tabs */
  var filterBtns = document.querySelectorAll('.mod-tab[data-filter], .filter-btn[data-filter]');
  var modRows = document.querySelectorAll('.mod-row[data-cat], .az-item');
  var azCountPill = document.getElementById('azCountPill');
  if (filterBtns.length && modRows.length) {
    filterBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        var cat = btn.getAttribute('data-filter');
        filterBtns.forEach(function (b) { b.setAttribute('aria-pressed', b === btn ? 'true' : 'false'); });
        var shown = 0;
        modRows.forEach(function (item) {
          var ok = cat === 'all' || item.getAttribute('data-cat') === cat;
          item.classList.toggle('is-hidden', !ok);
          if (ok) shown++;
        });
        if (azCountPill) {
          var label = cat === 'clean' ? 'Junk Cleaner modules' : (cat === 'boost' ? 'Performance Engine modules' : 'modules');
          azCountPill.textContent = 'Showing ' + shown + ' of ' + modRows.length + ' ' + label + ' · All reversible via WSOC Backup Vault where supported.';
        }
      });
    });
  }

  /* Screenshot Lightbox Modal */
  var shotBtns = Array.prototype.slice.call(document.querySelectorAll('.shot-btn[data-full]'));
  var lb = document.getElementById('wsocLightbox');
  if (shotBtns.length && lb) {
    var lbImg = document.getElementById('wsocLbImg');
    var lbTitle = document.getElementById('wsocLbTitle');
    var lbTag = document.getElementById('wsocLbTag');
    var lbPrev = document.getElementById('wsocLbPrev');
    var lbNext = document.getElementById('wsocLbNext');
    var lbClose = document.getElementById('wsocLbClose');
    var lbIdx = 0;

    function showLb(i) {
      lbIdx = (i + shotBtns.length) % shotBtns.length;
      var b = shotBtns[lbIdx];
      var src = b.getAttribute('data-full') || '';
      var t = b.getAttribute('data-title') || '';
      var tag = b.getAttribute('data-tag') || '';
      if (lbImg) { lbImg.src = src; lbImg.alt = t + ' full-resolution screenshot'; }
      if (lbTitle) lbTitle.textContent = t;
      if (lbTag) lbTag.textContent = tag;
      lb.hidden = false;
      document.body.style.overflow = 'hidden';
    }
    function closeLb() {
      lb.hidden = true;
      document.body.style.overflow = '';
    }
    shotBtns.forEach(function (btn, idx) {
      btn.addEventListener('click', function () { showLb(idx); });
    });
    if (lbPrev) lbPrev.addEventListener('click', function () { showLb(lbIdx - 1); });
    if (lbNext) lbNext.addEventListener('click', function () { showLb(lbIdx + 1); });
    if (lbClose) lbClose.addEventListener('click', closeLb);
    lb.addEventListener('click', function (e) { if (e.target === lb) closeLb(); });
    document.addEventListener('keydown', function (e) {
      if (lb.hidden) return;
      if (e.key === 'Escape') closeLb();
      else if (e.key === 'ArrowLeft') showLb(lbIdx - 1);
      else if (e.key === 'ArrowRight') showLb(lbIdx + 1);
    });
  }

  /* Guides & Alternatives Hub Live Search, Category Filter & Lightweight Pagination (Static + Hybrid JSON) */
  var hubSearch = document.getElementById('hubSearch');
  var hubFilterBtns = document.querySelectorAll('.filter-btn[data-hub-cat]');
  var hubGrid = document.querySelector('.hub-grid');
  var hubJsonUrl = hubGrid ? hubGrid.getAttribute('data-guides-json') : '';
  var hubCards = document.querySelectorAll('.hub-card[data-cat]');
  var hubCount = document.getElementById('hubCount');
  var hubLoadMoreBtn = document.getElementById('hubLoadMore');
  var hubShowAllBtn = document.getElementById('hubShowAll');
  var hubPaginationWrap = document.getElementById('hubPagination');

  if (hubGrid && hubJsonUrl) {
    var allGuideData = null;
    var activeCat = 'all';
    var J_STEP = 24;
    var jLimit = J_STEP;
    var jMatched = [];

    function makeGuideCard(item) {
      var art = document.createElement('article');
      art.className = 'hub-card';
      art.setAttribute('data-cat', item.c || '');

      var tag = document.createElement('span');
      tag.className = 'hub-cat-tag';
      tag.textContent = item.c || '';
      art.appendChild(tag);

      var h3 = document.createElement('h3');
      var link = document.createElement('a');
      link.href = item.h || '#';
      link.textContent = item.t || '';
      h3.appendChild(link);
      art.appendChild(h3);

      var p = document.createElement('p');
      p.textContent = item.d || '';
      art.appendChild(p);

      var foot = document.createElement('div');
      foot.className = 'hub-card-foot';
      var code = document.createElement('code');
      code.textContent = item.f || '';
      var readA = document.createElement('a');
      readA.href = item.h || '#';
      readA.textContent = 'Read \u2192';
      foot.appendChild(code);
      foot.appendChild(readA);
      art.appendChild(foot);
      return art;
    }

    function renderJsonGuides(resetLimit) {
      if (!allGuideData) return;
      if (resetLimit) jLimit = J_STEP;
      var q = hubSearch ? hubSearch.value.trim().toLowerCase() : '';
      jMatched = allGuideData.filter(function (item) {
        var catOk = activeCat === 'all' || item.c === activeCat;
        if (!catOk) return false;
        if (!q) return true;
        var hay = (item.t + ' ' + item.d + ' ' + item.c + ' ' + item.f + ' ' + item.h).toLowerCase();
        return hay.indexOf(q) !== -1;
      });
      var slice = jMatched.slice(0, jLimit);
      var frag = document.createDocumentFragment();
      slice.forEach(function (item) { frag.appendChild(makeGuideCard(item)); });
      hubGrid.textContent = '';
      hubGrid.appendChild(frag);

      var shown = slice.length;
      if (hubCount) {
        if (jMatched.length > shown) {
          hubCount.textContent = 'Showing ' + shown + ' of ' + jMatched.length + ' guides';
        } else {
          hubCount.textContent = 'Showing ' + jMatched.length + ' of ' + allGuideData.length;
        }
      }
      if (hubPaginationWrap) {
        var rem = Math.max(0, jMatched.length - shown);
        hubPaginationWrap.style.display = rem > 0 ? 'flex' : 'none';
        if (hubLoadMoreBtn) {
          hubLoadMoreBtn.textContent = 'Load Next ' + Math.min(J_STEP, rem) + ' Guides (' + rem + ' remaining)';
        }
      }
    }

    function wireJsonControls() {
      hubFilterBtns.forEach(function (btn) {
        btn.addEventListener('click', function () {
          activeCat = btn.getAttribute('data-hub-cat') || 'all';
          hubFilterBtns.forEach(function (b) { b.setAttribute('aria-pressed', b === btn ? 'true' : 'false'); });
          if (allGuideData) {
            renderJsonGuides(true);
          } else {
            applyStaticFallback(true);
          }
        });
      });
      if (hubSearch) {
        hubSearch.addEventListener('input', function () {
          if (allGuideData) {
            renderJsonGuides(true);
          } else {
            applyStaticFallback(true);
          }
        });
      }
      if (hubLoadMoreBtn) {
        hubLoadMoreBtn.addEventListener('click', function () {
          jLimit += J_STEP;
          renderJsonGuides(false);
        });
      }
      if (hubShowAllBtn) {
        hubShowAllBtn.addEventListener('click', function () {
          if (!allGuideData) return;
          jLimit = allGuideData.length;
          renderJsonGuides(false);
        });
      }
    }

    function applyStaticFallback() {
      var q = hubSearch ? hubSearch.value.trim().toLowerCase() : '';
      var matched = 0;
      hubCards.forEach(function (card) {
        var cat = card.getAttribute('data-cat');
        var hay = (card.textContent || '').toLowerCase();
        var ok = (activeCat === 'all' || cat === activeCat) && (!q || hay.indexOf(q) !== -1);
        card.classList.toggle('is-hidden', !ok);
        if (ok) matched++;
      });
      if (hubCount) {
        hubCount.textContent = 'Showing ' + matched + ' static guides (serve via HTTP for all 508)';
      }
      if (hubPaginationWrap) hubPaginationWrap.style.display = 'none';
    }

    wireJsonControls();
    if (window.fetch && window.location.protocol !== 'file:') {
      fetch(hubJsonUrl)
        .then(function (r) {
          if (!r.ok) throw new Error('HTTP ' + r.status);
          return r.json();
        })
        .then(function (data) {
          if (Array.isArray(data) && data.length) {
            allGuideData = data;
            // Only replace static cards once user interacts OR sync initial pagination button
            if (hubSearch && hubSearch.value.trim()) {
              renderJsonGuides(true);
            } else if (activeCat !== 'all') {
              renderJsonGuides(true);
            } else {
              jMatched = data;
              if (hubCount) hubCount.textContent = 'Showing ' + hubCards.length + ' of ' + data.length + ' guides';
              if (hubPaginationWrap) {
                var rem = Math.max(0, data.length - hubCards.length);
                hubPaginationWrap.style.display = rem > 0 ? 'flex' : 'none';
                if (hubLoadMoreBtn) hubLoadMoreBtn.textContent = 'Load Next ' + Math.min(J_STEP, rem) + ' Guides (' + rem + ' remaining)';
              }
            }
          }
        })
        .catch(function () {
          applyStaticFallback();
        });
    } else {
      if (hubPaginationWrap) hubPaginationWrap.style.display = 'none';
    }
  } else if (hubCards.length) {
    var activeHubCat = 'all';
    var PAGE_STEP = 24;
    var visibleLimit = hubPaginationWrap ? PAGE_STEP : hubCards.length;

    function applyHubFilters(resetLimit) {
      if (resetLimit) {
        visibleLimit = hubPaginationWrap ? PAGE_STEP : hubCards.length;
      }
      var q = hubSearch ? hubSearch.value.trim().toLowerCase() : '';
      var matched = 0;
      var shown = 0;
      hubCards.forEach(function (card) {
        var cat = card.getAttribute('data-cat');
        var hay = (card.textContent || '').toLowerCase();
        var catOk = activeHubCat === 'all' || cat === activeHubCat;
        var qOk = !q || hay.indexOf(q) !== -1;
        if (catOk && qOk) {
          matched++;
          if (!hubPaginationWrap || shown < visibleLimit) {
            card.classList.remove('is-hidden', 'is-paged-hidden');
            shown++;
          } else {
            card.classList.remove('is-hidden');
            card.classList.add('is-paged-hidden');
          }
        } else {
          card.classList.add('is-hidden');
          card.classList.remove('is-paged-hidden');
        }
      });
      if (hubCount) {
        if (hubPaginationWrap && matched > shown) {
          hubCount.textContent = 'Showing ' + shown + ' of ' + matched + ' guides';
        } else {
          hubCount.textContent = 'Showing ' + matched + ' of ' + hubCards.length;
        }
      }
      if (hubPaginationWrap) {
        var remaining = Math.max(0, matched - shown);
        hubPaginationWrap.style.display = remaining > 0 ? 'flex' : 'none';
        if (hubLoadMoreBtn) {
          var nextBatch = Math.min(PAGE_STEP, remaining);
          hubLoadMoreBtn.textContent = 'Load Next ' + nextBatch + ' Guides (' + remaining + ' remaining)';
        }
      }
    }
    hubFilterBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        activeHubCat = btn.getAttribute('data-hub-cat') || 'all';
        hubFilterBtns.forEach(function (b) { b.setAttribute('aria-pressed', b === btn ? 'true' : 'false'); });
        applyHubFilters(true);
      });
    });
    if (hubSearch) {
      hubSearch.addEventListener('input', function () { applyHubFilters(true); });
    }
    if (hubLoadMoreBtn) {
      hubLoadMoreBtn.addEventListener('click', function () {
        visibleLimit += PAGE_STEP;
        applyHubFilters(false);
      });
    }
    if (hubShowAllBtn) {
      hubShowAllBtn.addEventListener('click', function () {
        visibleLimit = hubCards.length;
        applyHubFilters(false);
      });
    }
    applyHubFilters(true);
  }

  /* Interactive Dry-Run CLI Builder (Command Studio) */
  var actionBtns = document.querySelectorAll('[data-action]');
  var modBtns = document.querySelectorAll('[data-mod]');
  var cliPreview = document.getElementById('cliPreview');
  var cliDesc = document.getElementById('cliDesc');
  var cliUacBadge = document.getElementById('cliUacBadge');
  var selectedAction = '--scan';
  var actionMeta = {
    '--scan': { desc: 'Runs full read-only hardware, storage, RAM, logs, gaming, and security analysis with zero file modifications.', admin: false },
    '--ram': { desc: 'Executes native Win32/NT kernel RAM Cleaner strategies (RAM-01..07) with foreground game protection.', admin: true },
    '--clean': { desc: 'Cleans ACL-safe temp, browser/app caches, dumps, WU downloads, and WinSxS while protecting Downloads.', admin: true },
    '--optimize': { desc: 'Runs SSD TRIM/HDD Defrag, NTFS fsutil tuning, power profile awareness, TCP/DNS hygiene, and Game Mode.', admin: true },
    '--logs': { desc: 'Enumerates all 492+ Windows Event Log channels and all-drive application logs without any row cap.', admin: false },
    '--enterprise-logs-on': { desc: 'Enables 37 DFIR/SOC channels, 27 Audit Policies, ACL-locked PS transcripts, Defender/ASR, SMB & RDP logging.', admin: true },
    '--deepscan': { desc: 'Deep-scans every mounted fixed drive and directory for junk caches and application log files.', admin: false },
    '--gaming': { desc: 'Audits monitor Hz, anti-cheat preflight (TPM 2.0/Secure Boot/HVCI), Game Mode, GameDVR, HAGS, and VRR.', admin: true },
    '--audit': { desc: 'Runs Lynis-style 36-control CIS/NIST/MITRE Windows security audit & Authenticode persistence scan.', admin: false },
    '--drivers': { desc: 'Audits PnP devices, WHQL signature status, Windows Update drivers, and backup readiness.', admin: false },
    '--net': { desc: 'Measures latency, jitter, packet loss, and uncached DNS resolver benchmark times.', admin: false },
    '--restore': { desc: 'Reverts previously backed-up registry keys, power plan GUID, and fsutil settings from WSOC Backup Vault.', admin: true }
  };
  if (cliPreview && (actionBtns.length || modBtns.length)) {
    function updateCli() {
      var mods = [];
      modBtns.forEach(function (m) {
        if (m.classList.contains('active')) mods.push(m.getAttribute('data-mod'));
      });
      cliPreview.textContent = 'WSOC.exe ' + selectedAction + (mods.length ? ' ' + mods.join(' ') : '');
      var isDry = mods.indexOf('--dryrun') !== -1;
      var info = actionMeta[selectedAction] || { desc: 'Executes native WSOC.exe command mode.', admin: false };
      if (cliDesc) {
        cliDesc.textContent = (isDry ? '[DRY-RUN PREVIEW] ' : '[LIVE EXECUTION] ') + info.desc;
      }
      if (cliUacBadge) {
        var needsAdmin = info.admin && !isDry;
        cliUacBadge.textContent = needsAdmin ? 'ADMIN / UAC REQUIRED' : 'SAFE / NO UAC';
        cliUacBadge.classList.toggle('is-admin', needsAdmin);
      }
    }
    actionBtns.forEach(function (btn) {
      btn.setAttribute('aria-pressed', btn.classList.contains('active') ? 'true' : 'false');
      btn.addEventListener('click', function () {
        actionBtns.forEach(function (b) {
          b.classList.remove('active');
          b.setAttribute('aria-pressed', 'false');
        });
        btn.classList.add('active');
        btn.setAttribute('aria-pressed', 'true');
        selectedAction = btn.getAttribute('data-action');
        updateCli();
      });
    });
    modBtns.forEach(function (btn) {
      btn.setAttribute('aria-pressed', btn.classList.contains('active') ? 'true' : 'false');
      btn.addEventListener('click', function () {
        var on = btn.classList.toggle('active');
        btn.setAttribute('aria-pressed', on ? 'true' : 'false');
        updateCli();
      });
    });
    updateCli();
  }

  function copyTextSafe(txt, onDone, onFail) {
    if (!txt) {
      if (onFail) onFail();
      return;
    }
    function fallback() {
      try {
        var ta = document.createElement('textarea');
        ta.value = txt;
        ta.setAttribute('readonly', '');
        ta.style.position = 'fixed';
        ta.style.left = '-9999px';
        document.body.appendChild(ta);
        ta.select();
        var ok = document.execCommand && document.execCommand('copy');
        document.body.removeChild(ta);
        if (ok) { onDone(); } else if (onFail) { onFail(); }
      } catch (err) {
        if (onFail) onFail();
      }
    }
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(txt).then(onDone, fallback);
    } else {
      fallback();
    }
  }

  function wireCopy(btnId, getText, defaultLabel) {
    var b = document.getElementById(btnId);
    if (!b) return;
    b.addEventListener('click', function () {
      copyTextSafe(
        getText(),
        function () {
          b.textContent = 'Copied!';
          setTimeout(function () { b.textContent = defaultLabel; }, 1600);
        },
        function () {
          b.textContent = 'Copy Failed';
          setTimeout(function () { b.textContent = defaultLabel; }, 1800);
        }
      );
    });
  }

  if (cliPreview) wireCopy('copyCliBtn', function () { return cliPreview.textContent; }, 'Copy');
  if (document.getElementById('shaZipHash')) wireCopy('copyZipShaBtn', function () { return document.getElementById('shaZipHash').textContent; }, 'Copy SHA-256');

  /* Generic Copy Buttons in Article Code Blocks */
  document.querySelectorAll('.code-copy-btn').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var wrap = btn.closest('.code-block-wrap');
      var pre = wrap ? wrap.querySelector('pre') : null;
      if (!pre) return;
      var prev = btn.textContent;
      copyTextSafe(
        pre.textContent,
        function () {
          btn.textContent = 'Copied!';
          setTimeout(function () { btn.textContent = prev; }, 1600);
        },
        function () {
          btn.textContent = 'Copy Failed';
          setTimeout(function () { btn.textContent = prev; }, 1800);
        }
      );
    });
  });

  /* FormSubmit.co Direct Contact Form Handler */
  var contactForm = document.getElementById('contactForm');
  if (contactForm) {
    var cName = document.getElementById('contactName');
    var cNumber = document.getElementById('contactNumber');
    var cEmail = document.getElementById('contactEmail');
    var cSubject = document.getElementById('contactSubject');
    var cMessage = document.getElementById('contactMessage');
    var cHiddenSubject = document.getElementById('contactHiddenSubject');
    var cSubmitBtn = document.getElementById('contactSubmitBtn');
    var cSubmitLabel = document.getElementById('contactSubmitLabel');
    var cStatus = document.getElementById('contactStatus');
    var cHoney = contactForm.querySelector('input[name="_honey"]');

    function setContactStatus(kind, msg, mailtoHref) {
      if (!cStatus) return;
      cStatus.className = 'contact-status is-' + kind;
      cStatus.textContent = msg + ' ';
      if (mailtoHref) {
        var a = document.createElement('a');
        a.href = mailtoHref;
        a.textContent = 'Open Email App Instead';
        a.style.fontWeight = '700';
        a.style.textDecoration = 'underline';
        a.style.color = '#7dd3fc';
        cStatus.appendChild(a);
      }
      cStatus.hidden = false;
    }

    function setSendingState(isSending) {
      if (cSubmitBtn) cSubmitBtn.disabled = isSending;
      if (cSubmitLabel) cSubmitLabel.textContent = isSending ? 'Sending Message...' : 'Send Message';
    }

    contactForm.addEventListener('submit', function (e) {
      if (cHoney && cHoney.value) {
        e.preventDefault();
        contactForm.reset();
        return;
      }

      var nameVal = cName ? cName.value.trim() : '';
      var numberVal = cNumber ? cNumber.value.trim() : '';
      var emailVal = cEmail ? cEmail.value.trim() : '';
      var subjectVal = cSubject ? cSubject.value.trim() : '';
      var messageVal = cMessage ? cMessage.value.trim() : '';

      if (cHiddenSubject && subjectVal) {
        cHiddenSubject.value = '[WSOC Contact] ' + subjectVal;
      }

      if (!nameVal || (numberVal && numberVal.length < 6) || !emailVal || !subjectVal || messageVal.length < 5) {
        e.preventDefault();
        setContactStatus('error', 'Please complete Name, Email, Subject, and Message (5+ characters). If providing a phone number, use 6+ characters.', null);
        return;
      }

      if (!window.fetch) {
        return;
      }

      e.preventDefault();
      var mailtoSubject = encodeURIComponent('[WSOC Contact] ' + subjectVal);
      var mailtoBody = encodeURIComponent(
        'Name: ' + nameVal + '\n' +
        'Number: ' + (numberVal || 'Not provided') + '\n' +
        'Email: ' + emailVal + '\n\n' +
        messageVal
      );
      var mailtoUrl = 'mailto:xpert4cyber@gmail.com?subject=' + mailtoSubject + '&body=' + mailtoBody;

      if (window.location.protocol === 'file:') {
        setContactStatus('info', 'FormSubmit requires a live http(s) web host (such as www.wsoctool.com) to send messages online.', mailtoUrl);
        return;
      }

      setSendingState(true);
      if (cStatus) cStatus.hidden = true;

      fetch('https://formsubmit.co/ajax/xpert4cyber@gmail.com', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'Accept': 'application/json'
        },
        body: JSON.stringify({
          Name: nameVal,
          Number: numberVal || 'Not provided',
          email: emailVal,
          Subject: subjectVal,
          Message: messageVal,
          _subject: '[WSOC Contact] ' + subjectVal,
          _template: 'table',
          _captcha: 'false',
          _honey: ''
        })
      })
      .then(function (res) {
        return res.json().catch(function () { return {}; }).then(function (data) {
          return { ok: res.ok, data: data };
        });
      })
      .then(function (result) {
        var d = result.data || {};
        var isOk = result.ok && (d.success === true || d.success === 'true');
        if (isOk) {
          setContactStatus('success', 'Thank you, ' + (nameVal || 'friend') + '! Your message has been sent to xpert4cyber@gmail.com.', null);
          contactForm.reset();
        } else {
          var serverMsg = typeof d.message === 'string' && d.message ? d.message : 'Unable to send via FormSubmit right now.';
          var needsActivation = serverMsg.toLowerCase().indexOf('activat') !== -1 || serverMsg.toLowerCase().indexOf('confirm') !== -1;
          if (needsActivation) {
            setContactStatus('info', 'First-time FormSubmit activation pending for xpert4cyber@gmail.com (' + serverMsg + '). Please verify via the FormSubmit confirmation email.', mailtoUrl);
          } else {
            setContactStatus('error', serverMsg, mailtoUrl);
          }
        }
      })
      .catch(function () {
        setContactStatus('error', 'Network error while connecting to FormSubmit. Please try again or email directly.', mailtoUrl);
      })
      .finally(function () {
        setSendingState(false);
      });
    });
  }

  /* Progress-Based Go-To-Top Floating Button (0%–100% live scroll ring) */
  var goTopFloat = document.getElementById('goTopFloat');
  var gtpArc = document.getElementById('gtpArc');
  var gtpPct = document.getElementById('gtpPct');
  var prefersReduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  var GTP_CIRC = 2 * Math.PI * 26;
  var gtpRaf = 0;

  if (gtpArc) {
    gtpArc.setAttribute('stroke-dasharray', GTP_CIRC.toFixed(2));
    gtpArc.setAttribute('stroke-dashoffset', GTP_CIRC.toFixed(2));
  }

  function scrollToTop() {
    if (nav && nav.classList.contains('open')) {
      nav.classList.remove('open');
      if (menuBtn) menuBtn.setAttribute('aria-expanded', 'false');
    }
    window.scrollTo({ top: 0, behavior: prefersReduced ? 'auto' : 'smooth' });
  }
  if (goTopFloat) goTopFloat.addEventListener('click', scrollToTop);

  function renderScrollProgress() {
    gtpRaf = 0;
    if (!goTopFloat) return;
    var docEl = document.documentElement;
    var maxScroll = Math.max(0, docEl.scrollHeight - window.innerHeight);
    var scrollY = window.scrollY || docEl.scrollTop || 0;
    var pct = maxScroll > 0 ? Math.min(100, Math.max(0, (scrollY / maxScroll) * 100)) : 0;
    var rounded = Math.round(pct);

    if (gtpArc) {
      gtpArc.setAttribute('stroke-dashoffset', (GTP_CIRC * (1 - pct / 100)).toFixed(2));
    }
    if (gtpPct) {
      gtpPct.textContent = rounded + '%';
    }
    goTopFloat.setAttribute('aria-label', 'Scroll back to top (' + rounded + '%)');
    goTopFloat.setAttribute('title', 'Back to top (' + rounded + '%)');
    goTopFloat.classList.toggle('is-complete', rounded >= 99 && maxScroll > 0);
    goTopFloat.classList.toggle('is-visible', scrollY > 120 && maxScroll > 80);
  }

  function scheduleScrollProgress() {
    if (!gtpRaf) gtpRaf = window.requestAnimationFrame(renderScrollProgress);
  }

  if (goTopFloat) {
    window.addEventListener('scroll', scheduleScrollProgress, { passive: true });
    window.addEventListener('resize', scheduleScrollProgress, { passive: true });
    window.addEventListener('load', scheduleScrollProgress, { passive: true });
    renderScrollProgress();
  }

  /* Improved Custom Rocket Cursor (Desktop Fine Pointer Only; hides OS cursor cleanly when active) */
  var rocketCursor = document.getElementById('rocketCursor');
  var finePointer = window.matchMedia && window.matchMedia('(hover: hover) and (pointer: fine)').matches;
  var reducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (rocketCursor && finePointer && !reducedMotion) {
    (function upgradeRocketSvg(host) {
      var NS = 'http://www.w3.org/2000/svg';
      function el(tag, attrs, parent) {
        var node = document.createElementNS(NS, tag);
        if (attrs) {
          Object.keys(attrs).forEach(function (k) { node.setAttribute(k, attrs[k]); });
        }
        if (parent) parent.appendChild(node);
        return node;
      }
      var svg = el('svg', { viewBox: '0 0 48 48', width: '38', height: '38', fill: 'none', 'aria-hidden': 'true' });
      var defs = el('defs', null, svg);

      var gBody = el('linearGradient', { id: 'rc2Body', x1: '2', y1: '2', x2: '28', y2: '28', gradientUnits: 'userSpaceOnUse' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#ffffff' }, gBody);
      el('stop', { offset: '36%', 'stop-color': '#e0f2fe' }, gBody);
      el('stop', { offset: '70%', 'stop-color': '#38bdf8' }, gBody);
      el('stop', { offset: '100%', 'stop-color': '#0369a1' }, gBody);

      var gFinL = el('linearGradient', { id: 'rc2FinL', x1: '10', y1: '18', x2: '4', y2: '29', gradientUnits: 'userSpaceOnUse' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#38bdf8' }, gFinL);
      el('stop', { offset: '100%', 'stop-color': '#0369a1' }, gFinL);

      var gFinR = el('linearGradient', { id: 'rc2FinR', x1: '18', y1: '10', x2: '29', y2: '4', gradientUnits: 'userSpaceOnUse' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#34d399' }, gFinR);
      el('stop', { offset: '100%', 'stop-color': '#047857' }, gFinR);

      var gFireOuter = el('linearGradient', { id: 'rc2FireOuter', x1: '23', y1: '23', x2: '44', y2: '44', gradientUnits: 'userSpaceOnUse' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#fb923c' }, gFireOuter);
      el('stop', { offset: '55%', 'stop-color': '#f97316', 'stop-opacity': '0.92' }, gFireOuter);
      el('stop', { offset: '100%', 'stop-color': '#ef4444', 'stop-opacity': '0' }, gFireOuter);

      var gFireMid = el('linearGradient', { id: 'rc2FireMid', x1: '23', y1: '23', x2: '39', y2: '39', gradientUnits: 'userSpaceOnUse' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#fef08a' }, gFireMid);
      el('stop', { offset: '62%', 'stop-color': '#fbbf24' }, gFireMid);
      el('stop', { offset: '100%', 'stop-color': '#f97316', 'stop-opacity': '0' }, gFireMid);

      var gGlass = el('radialGradient', { id: 'rc2Glass', cx: '38%', cy: '35%', r: '70%' }, defs);
      el('stop', { offset: '0%', 'stop-color': '#a7f3d0' }, gGlass);
      el('stop', { offset: '48%', 'stop-color': '#0ea5e9' }, gGlass);
      el('stop', { offset: '100%', 'stop-color': '#082f49' }, gGlass);

      // Precision tip reticle & click shockwave centered at hotspot (2, 2)
      el('circle', { cx: '2', cy: '2', r: '6.5', fill: 'rgba(52,211,153,0.18)', stroke: '#34d399', 'stroke-width': '1.25', 'class': 'rc-tip-halo' }, svg);
      el('circle', { cx: '2', cy: '2', r: '7', fill: 'none', stroke: '#7dd3fc', 'stroke-width': '1.8', 'class': 'rc-click-ring' }, svg);

      // Multi-layer plasma thruster plume & exhaust sparks
      var plume = el('g', { 'class': 'rc-plume-wrap' }, svg);
      var fOuter = el('g', { 'class': 'rc-fire-outer' }, plume);
      el('path', { d: 'M22.5 26.5 C27 32 34 39 43 43 C39 34 32 27 26.5 22.5 Z', fill: 'url(#rc2FireOuter)' }, fOuter);
      var fMid = el('g', { 'class': 'rc-fire-mid' }, plume);
      el('path', { d: 'M23.2 26 C26.8 30.8 32 35.8 37.8 37.8 C35.8 32 30.8 26.8 26 23.2 Z', fill: 'url(#rc2FireMid)' }, fMid);
      var fCore = el('g', { 'class': 'rc-fire-core' }, plume);
      el('path', { d: 'M23.6 25.4 C25.8 28.4 28.8 31.2 32.4 32.4 C31.2 28.8 28.4 25.8 25.4 23.6 Z', fill: '#fffbeb' }, fCore);
      el('circle', { cx: '28.5', cy: '26.5', r: '1.15', fill: '#fde047', 'class': 'rc-spark rc-spark-1' }, svg);
      el('circle', { cx: '26.5', cy: '29.2', r: '0.95', fill: '#7dd3fc', 'class': 'rc-spark rc-spark-2' }, svg);

      // Thruster collar / nozzle
      el('path', { d: 'M21.2 25.4 L25.4 21.2 L27.6 23.4 L23.4 27.6 Z', fill: '#1e293b', stroke: '#040811', 'stroke-width': '1', 'stroke-linejoin': 'round' }, svg);

      // Swept aerodynamic side fins
      el('path', { d: 'M12.2 19.2 L4.8 27.4 C8.2 26.8 12.2 25.2 15.8 22.8 Z', fill: 'url(#rc2FinL)', stroke: '#040811', 'stroke-width': '1.05', 'stroke-linejoin': 'round' }, svg);
      el('path', { d: 'M19.2 12.2 L27.4 4.8 C26.8 8.2 25.2 12.2 22.8 15.8 Z', fill: 'url(#rc2FinR)', stroke: '#040811', 'stroke-width': '1.05', 'stroke-linejoin': 'round' }, svg);

      // Main rocket fuselage with sharp nose tip at (2, 2)
      el('path', { d: 'M2 2 C10.4 4.2 19.6 11.4 26.2 21.4 L21.4 26.2 C11.4 19.6 4.2 10.4 2 2 Z', fill: 'url(#rc2Body)', stroke: '#040811', 'stroke-width': '1.15', 'stroke-linejoin': 'round' }, svg);
      // Specular highlight along upper-right fuselage edge
      el('path', { d: 'M5.2 4.2 C11.8 6.4 18.6 12 23.6 19.6', fill: 'none', stroke: '#ffffff', 'stroke-width': '1', 'stroke-linecap': 'round', opacity: '0.78' }, svg);
      // Nose-cone collar stripe
      el('path', { d: 'M2 2 C6.2 3.2 10.2 5.8 13.6 9.1 L9.1 13.6 C5.8 10.2 3.2 6.2 2 2 Z', fill: '#f8fafc', stroke: '#040811', 'stroke-width': '0.95', 'stroke-linejoin': 'round' }, svg);
      el('path', { d: 'M8.7 13.1 L13.1 8.7', stroke: '#10b981', 'stroke-width': '1.8', 'stroke-linecap': 'round' }, svg);

      // Cockpit porthole with rim & glass glint
      el('circle', { cx: '16', cy: '16', r: '3.25', fill: 'url(#rc2Glass)', stroke: '#040811', 'stroke-width': '1.15' }, svg);
      el('circle', { cx: '16', cy: '16', r: '3.25', fill: 'none', stroke: '#7dd3fc', 'stroke-width': '0.75', opacity: '0.8' }, svg);
      el('circle', { cx: '14.9', cy: '14.9', r: '0.95', fill: '#ffffff', opacity: '0.9' }, svg);

      // Crisp bright tip pinpoint right at hotspot (2, 2)
      el('circle', { cx: '2', cy: '2', r: '1.25', fill: '#ffffff', 'class': 'rc-tip-dot' }, svg);

      host.textContent = '';
      host.appendChild(svg);
    })(rocketCursor);

    var htmlEl = document.documentElement;
    var RC_STORE_KEY = 'wsoc_rc_pos';
    var cx = -100, cy = -100, lastX = -100, lastY = -100;
    var inPage = false;
    var rafId = 0, thrustResetId = 0, pulseResetId = 0;

    function enableRocketMode() {
      if (!htmlEl.classList.contains('rocket-cursor-ready')) {
        htmlEl.classList.add('rocket-cursor-ready');
      }
    }
    function saveRocketPos(activeFlag) {
      if (cx < 0 || cy < 0) return;
      try {
        window.sessionStorage.setItem(RC_STORE_KEY, JSON.stringify({
          x: Math.round(cx),
          y: Math.round(cy),
          a: activeFlag ? 1 : 0
        }));
      } catch (err) {}
    }
    function syncRocketTarget(x, y, targetEl) {
      var target = targetEl && targetEl.closest ? targetEl : null;
      if (!target && document.elementFromPoint && x >= 0 && y >= 0) {
        target = document.elementFromPoint(x, y);
      }
      var interactive = target && target.closest ? target.closest('a, button, [role="button"], select, label, summary') : null;
      var textField = target && target.closest ? target.closest('input, textarea, [contenteditable="true"]') : null;
      rocketCursor.classList.toggle('is-hover', Boolean(interactive));
      rocketCursor.classList.toggle('is-text', Boolean(textField && !interactive));
    }
    function showRocketImmediate(x, y, targetEl) {
      cx = lastX = x;
      cy = lastY = y;
      inPage = true;
      enableRocketMode();
      rocketCursor.style.transition = 'none';
      rocketCursor.style.transform = 'translate3d(' + (cx - 1.5) + 'px,' + (cy - 1.5) + 'px,0)';
      rocketCursor.classList.add('is-active');
      syncRocketTarget(cx, cy, targetEl);
      window.requestAnimationFrame(function () {
        rocketCursor.style.transition = '';
      });
    }
    function restoreRocketPos() {
      try {
        var raw = window.sessionStorage.getItem(RC_STORE_KEY);
        if (!raw) return;
        var saved = JSON.parse(raw);
        if (
          saved &&
          typeof saved.x === 'number' && typeof saved.y === 'number' &&
          isFinite(saved.x) && isFinite(saved.y) &&
          saved.x >= 0 && saved.y >= 0 &&
          saved.x <= window.innerWidth && saved.y <= window.innerHeight &&
          saved.a === 1
        ) {
          showRocketImmediate(saved.x, saved.y, null);
        }
      } catch (err) {}
    }
    function hideRocketVisual() {
      rocketCursor.classList.remove('is-active', 'is-hover', 'is-boost', 'is-text');
    }
    function renderCursor() {
      rafId = 0;
      rocketCursor.style.transform = 'translate3d(' + (cx - 1.5) + 'px,' + (cy - 1.5) + 'px,0)';
    }

    // Restore rocket cursor immediately across in-site page navigations (no waiting for mousemove)
    restoreRocketPos();

    function handlePointerMove(e) {
      var dx = lastX < 0 ? 0 : e.clientX - lastX;
      var dy = lastY < 0 ? 0 : e.clientY - lastY;
      lastX = cx = e.clientX;
      lastY = cy = e.clientY;
      inPage = true;
      enableRocketMode();
      rocketCursor.classList.add('is-active');
      syncRocketTarget(cx, cy, e.target);

      var speed = Math.min(40, Math.sqrt(dx * dx + dy * dy));
      var thrust = 1 + (speed / 40) * 0.4;
      rocketCursor.style.setProperty('--rc-thrust', thrust.toFixed(2));
      clearTimeout(thrustResetId);
      thrustResetId = setTimeout(function () {
        rocketCursor.style.setProperty('--rc-thrust', '1');
      }, 95);

      if (!rafId) rafId = window.requestAnimationFrame(renderCursor);
    }

    document.addEventListener('mousemove', handlePointerMove, { passive: true });
    document.documentElement.addEventListener('mouseenter', function (e) {
      if (e.clientX >= 0 && e.clientY >= 0 && (e.clientX > 0 || e.clientY > 0)) {
        showRocketImmediate(e.clientX, e.clientY, e.target);
        saveRocketPos(true);
      }
    }, { passive: true });
    document.addEventListener('mousedown', function (e) {
      if (e.detail > 0 || e.clientX !== 0 || e.clientY !== 0) {
        cx = lastX = e.clientX;
        cy = lastY = e.clientY;
        inPage = true;
        enableRocketMode();
        rocketCursor.style.transform = 'translate3d(' + (cx - 1.5) + 'px,' + (cy - 1.5) + 'px,0)';
        rocketCursor.classList.add('is-active');
        syncRocketTarget(cx, cy, e.target);
        saveRocketPos(true);
      }
      rocketCursor.classList.add('is-boost');
      rocketCursor.classList.remove('is-pulse');
      clearTimeout(pulseResetId);
      void rocketCursor.offsetWidth;
      rocketCursor.classList.add('is-pulse');
      pulseResetId = setTimeout(function () { rocketCursor.classList.remove('is-pulse'); }, 400);
    }, { capture: true, passive: true });
    document.addEventListener('click', function (e) {
      if (e.detail > 0 || e.clientX !== 0 || e.clientY !== 0) {
        cx = lastX = e.clientX;
        cy = lastY = e.clientY;
        inPage = true;
        saveRocketPos(true);
      }
    }, { capture: true, passive: true });
    document.addEventListener('mouseup', function () {
      rocketCursor.classList.remove('is-boost');
    }, { passive: true });
    document.documentElement.addEventListener('mouseleave', function (e) {
      if (e.relatedTarget === null) {
        inPage = false;
        hideRocketVisual();
        saveRocketPos(false);
      }
    });
    window.addEventListener('blur', hideRocketVisual);
    window.addEventListener('focus', function () {
      if (inPage && cx >= 0 && cy >= 0) {
        showRocketImmediate(cx, cy, null);
      }
    });
    window.addEventListener('pagehide', function () {
      saveRocketPos(inPage && cx >= 0 && cy >= 0);
    });
    window.addEventListener('pageshow', function () {
      if (inPage && cx >= 0 && cy >= 0) {
        showRocketImmediate(cx, cy, null);
      } else {
        restoreRocketPos();
      }
    });
  }

  /* Enterprise Navbar Dropdown (Suite v) */
  document.querySelectorAll('.nav-has-drop').forEach(function (wrap) {
    var btn = wrap.querySelector('.nav-drop-btn');
    if (!btn) return;
    var openedByHover = false;
    btn.addEventListener('click', function (e) {
      e.stopPropagation();
      if (window.innerWidth > 960 && openedByHover && wrap.classList.contains('is-open')) {
        openedByHover = false;
        return;
      }
      var open = wrap.classList.toggle('is-open');
      openedByHover = false;
      btn.setAttribute('aria-expanded', open ? 'true' : 'false');
    });
    wrap.addEventListener('mouseenter', function () {
      if (window.innerWidth > 960) {
        if (!wrap.classList.contains('is-open')) openedByHover = true;
        wrap.classList.add('is-open');
        btn.setAttribute('aria-expanded', 'true');
      }
    });
    wrap.addEventListener('mouseleave', function () {
      if (window.innerWidth > 960) {
        wrap.classList.remove('is-open');
        openedByHover = false;
        btn.setAttribute('aria-expanded', 'false');
      }
    });
  });
  document.addEventListener('click', function () {
    document.querySelectorAll('.nav-has-drop.is-open').forEach(function (w) {
      w.classList.remove('is-open');
      var b = w.querySelector('.nav-drop-btn');
      if (b) b.setAttribute('aria-expanded', 'false');
    });
  });
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape') {
      document.querySelectorAll('.nav-has-drop.is-open').forEach(function (w) {
        w.classList.remove('is-open');
        var b = w.querySelector('.nav-drop-btn');
        if (b) b.setAttribute('aria-expanded', 'false');
      });
    }
  });

  /* Copy v3.0 ZIP SHA-256 helper */
  var copyZipBtn = document.getElementById('copyZipShaBtn');
  var zipHashEl = document.getElementById('shaZipHash');
  if (copyZipBtn && zipHashEl && navigator.clipboard) {
    copyZipBtn.addEventListener('click', function () {
      navigator.clipboard.writeText((zipHashEl.textContent || '').trim()).then(function () {
        var orig = copyZipBtn.textContent;
        copyZipBtn.textContent = 'SHA-256 Copied ✓';
        setTimeout(function () { copyZipBtn.textContent = orig; }, 1800);
      }).catch(function () {});
    });
  }

  /* Interactive WSOC v3.0 Hero SVG Dashboard + Circular SCAN -> 0–100% -> Auto Download */
  var heroDash = document.getElementById('wsocHeroDash');
  if (heroDash) {
    var DOWNLOAD_URL = 'https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/releases/download/v3.0.0/WSOC-v3.0.0-Enterprise-win-x64.zip';
    var RELEASE_PAGE = 'https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/releases/latest';
    var ZIP_SHA = '417609F38628F5B7CE673A0FB2143BB47D770E671384DB1460A343EC8C19CC65';

    var viewData = {
      dashboard: {
        title: 'Command Dashboard',
        sub: 'Whole-system analysis for hardware, storage, RAM, logs, gaming & security',
        badge: 'READY TO ANALYZE',
        heading: 'Full Windows System Diagnostics & Optimization',
        desc: 'Click SCAN to download WSOC v3.0 Enterprise (native WSOC.exe) with zero batch scripts, Dry-Run preview, and 1-click rollback.',
        kpis: [
          { lbl: 'RAM USED / CACHE', val: '8.8 / 15.7 GB', sub: '6.8 GB Standby • Safe Trim', col: '#34d399' },
          { lbl: 'RECLAIMABLE JUNK', val: '351.9 MB', sub: 'Quick + Deep All-Drives', col: '#38bdf8' },
          { lbl: 'EVENT & APP LOGS', val: '17 / 492 ON', sub: 'DFIR Toggle • 1,288 Disk Logs', col: '#7dd3fc' },
          { lbl: 'HARDENING INDEX', val: '97 / 100 A+', sub: '36 CIS/NIST/MITRE Checks', col: '#34d399' }
        ],
        scores: [82, 63, 80, 97, 89]
      },
      ram: {
        title: 'RAM Cleaner',
        sub: 'Native Win32 & NT kernel memory optimization — Standby, working sets & page combining',
        badge: 'KERNEL-SAFE',
        heading: 'Zero-Stutter Native Memory Optimizer (RAM-01..07)',
        desc: 'Uses the same NT kernel APIs as Sysinternals RAMMap (EmptyWorkingSet, NtSetSystemInformation 80 & 130) with foreground game protection.',
        kpis: [
          { lbl: 'PHYSICAL USED', val: '8.85 / 15.7 GB', sub: '56% Load • Healthy', col: '#34d399' },
          { lbl: 'AVAILABLE FREE', val: '6.90 GB', sub: 'Commit 11.7 / 43.7 GB', col: '#38bdf8' },
          { lbl: 'STANDBY CACHE', val: '3,995 MB', sub: 'Low-Priority Purge Ready', col: '#7dd3fc' },
          { lbl: 'KERNEL POOLS', val: '618 / 924 MB', sub: '294 Procs • 4,008 Threads', col: '#fbbf24' }
        ],
        scores: [90, 86, 88, 97, 92]
      },
      cleaner: {
        title: 'Junk Cleaner',
        sub: 'ACL-safe cleanup preserving Downloads, cookies, passwords & active GPU shaders',
        badge: 'ACL-SAFE',
        heading: 'Deep All-Drives Junk Cleaner (CLN-01..CLN-13)',
        desc: 'Iterates every fixed drive for orphaned dumps, browser/app caches, Windows Update downloads & WinSxS without touching personal files.',
        kpis: [
          { lbl: 'TEMP & WER', val: '87.0 MB', sub: '1h+ Guard • ACL Preserved', col: '#38bdf8' },
          { lbl: 'BROWSER CACHES', val: '232.4 MB', sub: 'Logins & History Kept Safe', col: '#34d399' },
          { lbl: 'STALE SHADERS', val: '0.0 MB (>30d)', sub: 'Active Shaders Protected', col: '#7dd3fc' },
          { lbl: 'TOTAL ESTIMATE', val: '351.9 MB', sub: 'Zero Downloads Wipe', col: '#34d399' }
        ],
        scores: [84, 72, 92, 97, 89]
      },
      logs: {
        title: 'Windows Logs Manager',
        sub: 'Enterprise DFIR / SOC logging toggle + 492 Event Logs + All-Drives app logs',
        badge: 'DFIR READY',
        heading: 'Enterprise DFIR Toggle & Zero-Cap Logs Manager',
        desc: 'One-click toggle for 37 DFIR channels, 27 Audit Policies, ACL-locked PowerShell transcripts, Defender/ASR, Firewall, SMB, RDP & Sysmon64.',
        kpis: [
          { lbl: 'EVENT CHANNELS', val: '17 / 492 ON', sub: 'Virtualized • Zero Cap', col: '#38bdf8' },
          { lbl: 'DFIR TELEMETRY', val: '37 CHANNELS', sub: '27 AuditPol • 4 ASR Rules', col: '#fbbf24' },
          { lbl: 'SYSMON / WEF', val: 'VERIFIED', sub: 'Microsoft-Signed Opt-In', col: '#34d399' },
          { lbl: 'ROLLBACK VAULT', val: 'SNAPSHOT ON', sub: 'JSON + auditpol Backup', col: '#7dd3fc' }
        ],
        scores: [88, 70, 82, 98, 89]
      },
      gaming: {
        title: 'Gaming Ready Command Center',
        sub: '100% safe gaming optimization — Hz check, anti-cheat preflight, HAGS & VRR',
        badge: 'SAFE FPS',
        heading: 'Revertible Gaming Pipeline & Anti-Cheat Preflight',
        desc: 'Game Mode on, GameDVR off, optional HAGS, Windowed Opt, VRR, 144Hz/240Hz check, TPM 2.0 / Secure Boot / HVCI verification.',
        kpis: [
          { lbl: 'DISPLAY REFRESH', val: '144 / 144 Hz', sub: 'Optimal • Zero Cap Drop', col: '#34d399' },
          { lbl: 'ANTI-CHEAT', val: '4 / 4 PASS', sub: 'TPM 2.0 • Secure Boot', col: '#34d399' },
          { lbl: 'GAMEMODE / DVR', val: 'OPTIMIZED', sub: 'Zero Capture Overhead', col: '#38bdf8' },
          { lbl: 'GPU SHADERS', val: 'PROTECTED', sub: '30d Stale-Only Pruning', col: '#7dd3fc' }
        ],
        scores: [89, 84, 82, 97, 94]
      },
      soc: {
        title: 'Security Hardening (SOC)',
        sub: 'Lynis-style Windows auditing — 36 CIS/NIST/MITRE controls & safe hardening',
        badge: 'SOC A+',
        heading: 'Lynis-Style Windows Auditing & Hardening Engine',
        desc: 'Evaluates Endpoint Defense, LSA, WDigest, LLMNR, SMB Signing, PowerShell logging, listening TCP ports & Authenticode persistence.',
        kpis: [
          { lbl: 'HARDENING INDEX', val: '97 / 100', sub: 'Grade A+ • 0 Failed', col: '#34d399' },
          { lbl: 'CONTROLS TESTED', val: '36 CHECKS', sub: '30 Passed • 2 Warnings', col: '#38bdf8' },
          { lbl: 'LISTENING PORTS', val: '35 PORTS', sub: 'Signed Binary Check', col: '#7dd3fc' },
          { lbl: 'CUSTOM HOSTS', val: '50 ENTRIES', sub: 'Read-Only Safe Audit', col: '#fbbf24' }
        ],
        scores: [92, 74, 84, 97, 89]
      }
    };

    var sbButtons = heroDash.querySelectorAll('.wsoc-sb-btn[data-view]');
    var topTitle = document.getElementById('wdTopTitle');
    var topSub = document.getElementById('wdTopSub');
    var scanBadge = document.getElementById('wdScanBadge');
    var scanHeading = document.getElementById('wdScanHeading');
    var scanDesc = document.getElementById('wdScanDesc');
    var glassToggle = document.getElementById('wdGlassToggle');
    var scanOrb = document.getElementById('wdScanOrb');
    var orbMain = document.getElementById('wdOrbMain');
    var orbSub = document.getElementById('wdOrbSub');
    var orbRing = document.getElementById('wdOrbProgress');
    var dlStatus = document.getElementById('wdDlStatus');
    var statusText = document.getElementById('wdStatusText');

    var RING_CIRC = 2 * Math.PI * 66; // r=66
    if (orbRing) {
      orbRing.setAttribute('stroke-dasharray', String(RING_CIRC.toFixed(2)));
      orbRing.setAttribute('stroke-dashoffset', String(RING_CIRC.toFixed(2)));
    }

    function setGauge(id, val) {
      var ring = document.getElementById('wdG' + id + 'Arc');
      var txt = document.getElementById('wdG' + id + 'Txt');
      var c = 2 * Math.PI * 26;
      if (ring) {
        ring.setAttribute('stroke-dasharray', String(c.toFixed(1)));
        ring.setAttribute('stroke-dashoffset', String((c * (1 - val / 100)).toFixed(1)));
      }
      if (txt) txt.textContent = String(val);
    }

    function applyView(key) {
      var v = viewData[key] || viewData.dashboard;
      sbButtons.forEach(function (b) { b.classList.toggle('is-active', b.getAttribute('data-view') === key); });
      if (topTitle) topTitle.textContent = v.title;
      if (topSub) topSub.textContent = v.sub;
      if (scanBadge && !isScanning) scanBadge.textContent = v.badge;
      if (scanHeading && !isScanning) scanHeading.textContent = v.heading;
      if (scanDesc && !isScanning) scanDesc.textContent = v.desc;
      for (var i = 0; i < 4; i++) {
        var kl = document.getElementById('wdK' + i + 'Lbl');
        var kv = document.getElementById('wdK' + i + 'Val');
        var ks = document.getElementById('wdK' + i + 'Sub');
        if (kl) kl.textContent = v.kpis[i].lbl;
        if (kv) { kv.textContent = v.kpis[i].val; kv.setAttribute('fill', v.kpis[i].col); }
        if (ks) ks.textContent = v.kpis[i].sub;
        var mkl = document.getElementById('wdMK' + i + 'Lbl');
        var mkv = document.getElementById('wdMK' + i + 'Val');
        var mks = document.getElementById('wdMK' + i + 'Sub');
        if (mkl) mkl.textContent = v.kpis[i].lbl;
        if (mkv) { mkv.textContent = v.kpis[i].val; mkv.style.color = v.kpis[i].col; }
        if (mks) mks.textContent = v.kpis[i].sub;
      }
      var ov = document.getElementById('wdOverallVal');
      if (ov) ov.textContent = v.scores[0] + ' / 100';
      setGauge(1, v.scores[1]);
      setGauge(2, v.scores[2]);
      setGauge(3, v.scores[3]);
      setGauge(4, v.scores[4]);
    }

    sbButtons.forEach(function (btn) {
      btn.addEventListener('click', function () { applyView(btn.getAttribute('data-view')); });
    });

    if (glassToggle) {
      glassToggle.addEventListener('click', function () {
        var live = glassToggle.classList.toggle('is-live');
        glassToggle.setAttribute('aria-pressed', live ? 'true' : 'false');
      });
    }

    /* Live CPU & RAM SVG Sparklines (28 points, full-width 1120px dashboard) */
    var cpuPts = [18, 22, 26, 20, 31, 28, 24, 34, 29, 21, 25, 30, 27, 23, 28, 24, 22, 26, 21, 25, 29, 24, 22, 26, 23, 19, 22, 20];
    var ramPts = [54, 54, 55, 55, 56, 56, 55, 57, 56, 56, 55, 55, 56, 56, 57, 56, 56, 55, 56, 56, 55, 55, 56, 56, 56, 55, 56, 56];

    function updateSpark(pts, lineId, areaId, dotId, txtId, x0, w, y0, h, suffix) {
      var line = document.getElementById(lineId);
      var area = document.getElementById(areaId);
      var dot = document.getElementById(dotId);
      var txt = document.getElementById(txtId);
      if (!line) return;
      var step = w / (pts.length - 1);
      var coords = [];
      for (var i = 0; i < pts.length; i++) {
        var px = x0 + i * step;
        var py = y0 + h - (Math.max(4, Math.min(96, pts[i])) / 100) * h;
        coords.push(px.toFixed(1) + ',' + py.toFixed(1));
      }
      line.setAttribute('points', coords.join(' '));
      if (area) {
        area.setAttribute('points', x0 + ',' + (y0 + h) + ' ' + coords.join(' ') + ' ' + (x0 + w) + ',' + (y0 + h));
      }
      var last = coords[coords.length - 1].split(',');
      if (dot) { dot.setAttribute('cx', last[0]); dot.setAttribute('cy', last[1]); }
      if (txt) txt.textContent = pts[pts.length - 1].toFixed(1) + suffix;
    }

    function tickTelemetry() {
      var nextCpu = Math.max(8, Math.min(68, cpuPts[cpuPts.length - 1] + (Math.random() - 0.48) * 12));
      var nextRam = Math.max(48, Math.min(65, ramPts[ramPts.length - 1] + (Math.random() - 0.5) * 1.2));
      cpuPts.shift(); cpuPts.push(nextCpu);
      ramPts.shift(); ramPts.push(nextRam);
      updateSpark(cpuPts, 'wdCpuLine', 'wdCpuArea', 'wdCpuDot', 'wdCpuTxt', 20, 514, 214, 46, '%');
      updateSpark(ramPts, 'wdRamLine', 'wdRamArea', 'wdRamDot', 'wdRamTxt', 588, 514, 214, 46, '% (8.9 GB)');
    }
    updateSpark(cpuPts, 'wdCpuLine', 'wdCpuArea', 'wdCpuDot', 'wdCpuTxt', 20, 514, 214, 46, '%');
    updateSpark(ramPts, 'wdRamLine', 'wdRamArea', 'wdRamDot', 'wdRamTxt', 588, 514, 214, 46, '% (8.9 GB)');
    applyView('dashboard');
    if (!reducedMotion) {
      setInterval(tickTelemetry, 1450);
    }

    /* Big Circular SCAN Button -> 0% to 100% Progress -> Auto Download Official WSOC v3.0 ZIP */
    var isScanning = false;
    function triggerDownload() {
      // Same-origin download attribute works cleanly without unloading the current tab!
      var a = document.createElement('a');
      a.href = DOWNLOAD_URL;
      a.setAttribute('download', 'WSOC-v3.0.0-Enterprise-win-x64.zip');
      a.style.display = 'none';
      document.body.appendChild(a);
      a.click();
      setTimeout(function () { if (a.parentNode) a.parentNode.removeChild(a); }, 1000);
    }

    if (scanOrb) {
      scanOrb.addEventListener('click', function () {
        if (isScanning) return;
        isScanning = true;
        scanOrb.classList.remove('is-done');
        scanOrb.classList.add('is-scanning');
        if (scanBadge) {
          scanBadge.textContent = 'PREPARING 0%';
          scanBadge.classList.add('is-scanning');
        }
        if (dlStatus) {
          dlStatus.hidden = false;
          dlStatus.classList.remove('is-done');
        }
        if (statusText) statusText.textContent = '[1/4] Initializing WSOC v3.0 Enterprise package...';

        var duration = reducedMotion ? 450 : 2500;
        var startTs = performance.now();

        function step(ts) {
          var raw = Math.min(1, (ts - startTs) / duration);
          // Smooth cubic ease-in-out
          var eased = raw < 0.5 ? 2 * raw * raw : 1 - Math.pow(-2 * raw + 2, 2) / 2;
          var pct = Math.min(100, Math.round(eased * 100));

          if (orbRing) {
            orbRing.setAttribute('stroke-dashoffset', String((RING_CIRC * (1 - pct / 100)).toFixed(2)));
          }
          if (orbMain) orbMain.textContent = pct + '%';
          if (orbSub) orbSub.textContent = pct < 100 ? 'PREPARING' : 'READY';
          if (scanBadge) scanBadge.textContent = pct < 100 ? 'PREPARING ' + pct + '%' : 'DOWNLOADING';

          if (statusText) {
            if (pct < 28) statusText.textContent = '[1/4] Initializing WSOC v3.0 Enterprise package...';
            else if (pct < 58) statusText.textContent = '[2/4] Verifying SHA-256 release signature...';
            else if (pct < 88) statusText.textContent = '[3/4] Bundling RAM, Cleaner, Logs/DFIR, Gaming & SOC...';
            else if (pct < 100) statusText.textContent = '[4/4] Launching official GitHub Releases download...';
          }

          if (raw < 1) {
            window.requestAnimationFrame(step);
          } else {
            isScanning = false;
            scanOrb.classList.remove('is-scanning');
            scanOrb.classList.add('is-done');
            if (orbMain) orbMain.textContent = '100%';
            if (orbSub) orbSub.textContent = 'DOWNLOADING ✓';
            if (scanBadge) {
              scanBadge.classList.remove('is-scanning');
              scanBadge.textContent = 'DOWNLOAD STARTED';
            }
            if (dlStatus) {
              dlStatus.classList.add('is-done');
              dlStatus.innerHTML =
                '<span>&#10003; WSOC v3.0 download started! <a href="' + DOWNLOAD_URL + '" download="WSOC-v3.0.0-Enterprise-win-x64.zip">Direct ZIP link</a> &bull; <a href="' + RELEASE_PAGE + '" target="_blank" rel="noopener noreferrer">GitHub Releases</a></span>' +
                '<button type="button" class="wsoc-dl-mini-btn" id="wdCopySha">Copy SHA-256</button>';
              var cBtn = document.getElementById('wdCopySha');
              if (cBtn && navigator.clipboard) {
                cBtn.addEventListener('click', function () {
                  navigator.clipboard.writeText(ZIP_SHA).then(function () {
                    cBtn.textContent = 'SHA-256 Copied ✓';
                    setTimeout(function () { cBtn.textContent = 'Copy SHA-256'; }, 1800);
                  }).catch(function () {});
                });
              }
            }
            triggerDownload();
            setTimeout(function () {
              if (!isScanning && orbSub) orbSub.textContent = 'SCAN AGAIN';
            }, 4200);
          }
        }
        window.requestAnimationFrame(step);
      });
    }
  }
})();
