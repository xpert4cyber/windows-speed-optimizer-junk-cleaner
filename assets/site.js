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

  /* Home A-Z Strategy Filter */
  var filterBtns = document.querySelectorAll('.filter-btn[data-filter]');
  var azItems = document.querySelectorAll('.az-item');
  if (filterBtns.length && azItems.length) {
    filterBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        var cat = btn.getAttribute('data-filter');
        filterBtns.forEach(function (b) { b.setAttribute('aria-pressed', b === btn ? 'true' : 'false'); });
        azItems.forEach(function (item) {
          if (cat === 'all' || item.getAttribute('data-cat') === cat) {
            item.classList.remove('is-hidden');
          } else {
            item.classList.add('is-hidden');
          }
        });
      });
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

  /* Interactive Dry-Run CLI Builder */
  var actionBtns = document.querySelectorAll('[data-action]');
  var modBtns = document.querySelectorAll('[data-mod]');
  var cliPreview = document.getElementById('cliPreview');
  var selectedAction = '/ALL';
  if (cliPreview && (actionBtns.length || modBtns.length)) {
    function updateCli() {
      var mods = [];
      modBtns.forEach(function (m) {
        if (m.classList.contains('active')) mods.push(m.getAttribute('data-mod'));
      });
      cliPreview.textContent = '"WSOC - Windows Speed Optimizer & Junk Cleaner.bat" ' + selectedAction + (mods.length ? ' ' + mods.join(' ') : '');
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

  if (cliPreview) wireCopy('copyCliBtn', function () { return cliPreview.textContent; }, 'Copy Command');
  if (document.getElementById('shaHash')) wireCopy('copyShaBtn', function () { return document.getElementById('shaHash').textContent; }, 'Copy .BAT SHA-256');
  if (document.getElementById('shaZipHash')) wireCopy('copyZipShaBtn', function () { return document.getElementById('shaZipHash').textContent; }, 'Copy .ZIP SHA-256');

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

  /* Go to Top Rocket Button & Floating Button */
  var goTopFooter = document.getElementById('goTopFooter');
  var goTopFloat = document.getElementById('goTopFloat');
  var siteFooter = document.getElementById('siteFooter');
  var footerVisible = false;

  function scrollToTop() {
    if (nav && nav.classList.contains('open')) {
      nav.classList.remove('open');
      if (menuBtn) menuBtn.setAttribute('aria-expanded', 'false');
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }
  if (goTopFooter) goTopFooter.addEventListener('click', scrollToTop);
  if (goTopFloat) goTopFloat.addEventListener('click', scrollToTop);

  function syncFloatBtn() {
    if (!goTopFloat) return;
    if (window.scrollY > 360 && !footerVisible) {
      goTopFloat.classList.add('is-visible');
    } else {
      goTopFloat.classList.remove('is-visible');
    }
  }
  if (siteFooter && 'IntersectionObserver' in window) {
    var obs = new IntersectionObserver(function (entries) {
      footerVisible = entries.some(function (e) { return e.isIntersecting; });
      syncFloatBtn();
    }, { threshold: 0.1 });
    obs.observe(siteFooter);
  }
  window.addEventListener('scroll', syncFloatBtn, { passive: true });
  syncFloatBtn();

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

  /* Hero Storage Sectors Scanning Background Animation */
  var sectorCanvas = document.getElementById('heroSectorCanvas');
  var heroEl = document.getElementById('top');
  if (sectorCanvas && heroEl && sectorCanvas.getContext) {
    var ctx = sectorCanvas.getContext('2d');
    var cell = 13;
    var block = 10;
    var cols = 0;
    var rows = 0;
    var totalCells = 0;
    var states = [];
    var scanIdx = 0;
    var heroVisible = true;
    var lastTick = 0;
    var sectorRaf = 0;

    function seedSectorState(isScanned) {
      if (!isScanned) return 0;
      var r = Math.random();
      if (r < 0.016) return 3;
      if (r < 0.095) return 2;
      return 1;
    }

    function buildGrid() {
      var rect = heroEl.getBoundingClientRect();
      var dpr = Math.min(window.devicePixelRatio || 1, 2);
      var w = Math.max(300, Math.floor(rect.width));
      var h = Math.max(320, Math.floor(rect.height));
      sectorCanvas.width = Math.floor(w * dpr);
      sectorCanvas.height = Math.floor(h * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

      cols = Math.ceil(w / cell);
      rows = Math.ceil(h / cell);
      totalCells = cols * rows;
      scanIdx = Math.floor(totalCells * 0.42);
      states = new Uint8Array(totalCells);
      for (var i = 0; i < totalCells; i++) {
        states[i] = seedSectorState(i < scanIdx);
      }
      drawGrid();
    }

    function drawGrid() {
      var w = sectorCanvas.width;
      var h = sectorCanvas.height;
      ctx.clearRect(0, 0, w, h);

      for (var i = 0; i < totalCells; i++) {
        var c = i % cols;
        var r = Math.floor(i / cols);
        var x = c * cell + 1.5;
        var y = r * cell + 1.5;
        var st = states[i];

        if (i === scanIdx || i === scanIdx - 1) {
          ctx.fillStyle = '#00b4ff';
          ctx.fillRect(x, y, block, block);
          ctx.fillStyle = 'rgba(125, 211, 252, 0.7)';
          ctx.fillRect(x + 1, y + 1, block - 2, 2);
        } else if (i < scanIdx && i >= scanIdx - 4) {
          ctx.fillStyle = '#38bdf8';
          ctx.fillRect(x, y, block, block);
        } else if (st === 1) {
          ctx.fillStyle = '#22c55e';
          ctx.fillRect(x, y, block, block);
          ctx.fillStyle = 'rgba(134, 239, 172, 0.35)';
          ctx.fillRect(x + 1, y + 1, block - 2, 2);
        } else if (st === 2) {
          ctx.fillStyle = '#eab308';
          ctx.fillRect(x, y, block, block);
          ctx.fillStyle = 'rgba(254, 240, 138, 0.4)';
          ctx.fillRect(x + 1, y + 1, block - 2, 2);
        } else if (st === 3) {
          ctx.fillStyle = '#ef4444';
          ctx.fillRect(x, y, block, block);
        } else {
          ctx.fillStyle = '#283548';
          ctx.fillRect(x, y, block, block);
          ctx.fillStyle = 'rgba(148, 163, 184, 0.22)';
          ctx.fillRect(x + 1, y + 1, block - 2, 2);
        }
      }
    }

    function tickScan(ts) {
      sectorRaf = 0;
      if (!heroVisible || reducedMotion) return;
      if (ts - lastTick >= 42) {
        lastTick = ts;
        var step = Math.max(2, Math.floor(cols / 16));
        for (var s = 0; s < step; s++) {
          if (scanIdx < totalCells) {
            var prev = states[scanIdx];
            states[scanIdx] = (prev === 2 || prev === 3) ? 1 : seedSectorState(true);
            scanIdx++;
          } else {
            scanIdx = 0;
            for (var k = 0; k < totalCells; k++) {
              var r2 = Math.random();
              states[k] = r2 < 0.015 ? 3 : (r2 < 0.08 ? 2 : 0);
            }
          }
        }
        drawGrid();
      }
      sectorRaf = window.requestAnimationFrame(tickScan);
    }

    buildGrid();
    window.addEventListener('resize', buildGrid, { passive: true });
    if ('IntersectionObserver' in window) {
      var heroObs = new IntersectionObserver(function (entries) {
        heroVisible = entries.some(function (e) { return e.isIntersecting; });
        if (heroVisible && !reducedMotion && !sectorRaf) {
          sectorRaf = window.requestAnimationFrame(tickScan);
        }
      }, { threshold: 0.05 });
      heroObs.observe(heroEl);
    }
    if (!reducedMotion) {
      sectorRaf = window.requestAnimationFrame(tickScan);
    }
  }

  /* Pause Off-Screen Section SVG Animations */
  var bgSvgs = document.querySelectorAll('.sec-bg svg');
  if (reducedMotion) {
    bgSvgs.forEach(function (svgEl) {
      if (svgEl.pauseAnimations) svgEl.pauseAnimations();
    });
  } else if ('IntersectionObserver' in window && bgSvgs.length) {
    var bgObs = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        var svgEl = entry.target.querySelector('.sec-bg svg');
        if (!svgEl) return;
        if (entry.isIntersecting) {
          if (svgEl.unpauseAnimations) svgEl.unpauseAnimations();
        } else {
          if (svgEl.pauseAnimations) svgEl.pauseAnimations();
        }
      });
    }, { rootMargin: '220px 0px', threshold: 0.01 });

    document.querySelectorAll('main > section').forEach(function (sec) {
      var svgEl = sec.querySelector('.sec-bg svg');
      if (!svgEl) return;
      if (svgEl.pauseAnimations) svgEl.pauseAnimations();
      bgObs.observe(sec);
    });
  }
})();
