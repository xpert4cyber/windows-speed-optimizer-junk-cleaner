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

  /* Guides & Alternatives Hub Live Search, Category Filter & Lightweight Pagination */
  var hubSearch = document.getElementById('hubSearch');
  var hubFilterBtns = document.querySelectorAll('.filter-btn[data-hub-cat]');
  var hubCards = document.querySelectorAll('.hub-card[data-cat]');
  var hubCount = document.getElementById('hubCount');
  var hubLoadMoreBtn = document.getElementById('hubLoadMore');
  var hubShowAllBtn = document.getElementById('hubShowAll');
  var hubPaginationWrap = document.getElementById('hubPagination');
  if (hubCards.length) {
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

  /* Custom Rocket Cursor (Desktop Fine Pointer Only) */
  var rocketCursor = document.getElementById('rocketCursor');
  var finePointer = window.matchMedia && window.matchMedia('(hover: hover) and (pointer: fine)').matches;
  var reducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (rocketCursor && finePointer && !reducedMotion) {
    var cx = -100, cy = -100, rafId = 0;
    function renderCursor() {
      rafId = 0;
      rocketCursor.style.transform = 'translate3d(' + (cx + 14) + 'px,' + (cy + 14) + 'px,0)';
    }
    document.addEventListener('mousemove', function (e) {
      cx = e.clientX;
      cy = e.clientY;
      rocketCursor.classList.add('is-active');
      var interactive = e.target && e.target.closest ? e.target.closest('a, button, [role="button"], input, textarea, select') : null;
      if (interactive) {
        rocketCursor.classList.add('is-hover');
      } else {
        rocketCursor.classList.remove('is-hover');
      }
      if (!rafId) rafId = window.requestAnimationFrame(renderCursor);
    }, { passive: true });
    document.addEventListener('mousedown', function () { rocketCursor.classList.add('is-boost'); });
    document.addEventListener('mouseup', function () { rocketCursor.classList.remove('is-boost'); });
    document.addEventListener('mouseleave', function () { rocketCursor.classList.remove('is-active'); });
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
