(() => {
  'use strict';
  const byId = id => document.getElementById(id);
  const root = document.documentElement;
  const query = byId('query');
  const toc = byId('toc');
  const results = byId('results');
  const menu = byId('menu');
  const pages = [...document.querySelectorAll('main article')];
  const switches = [...document.querySelectorAll('#audience button')];
  const contents = [...toc.querySelectorAll('a')];
  const labels = new Map(contents.map(a => [a.hash.slice(1), a.lastChild.textContent]));
  const last = {human: 'home', ai: 'ai'};
  const width = matchMedia('(max-width: 960px)');
  const entries = [];
  let current;

  function toggleMenu(open) {
    root.classList.toggle('menu-open', open);
    menu.setAttribute('aria-expanded', String(open));
  }
  menu.onclick = () => toggleMenu(!root.classList.contains('menu-open'));
  byId('print').onclick = () => window.print();
  width.addEventListener('change', () => toggleMenu(false));
  byId('reading').addEventListener('click', () => toggleMenu(false));

  function setLink(id, page, dir) {
    const node = byId(id);
    node.hidden = !page;
    if (page) {
      node.href = '#' + page.id;
      node.textContent = dir === 1 ? labels.get(page.id) + ' →' : '← ' + labels.get(page.id);
    }
  }

  function progress() {
    const scrollable = root.scrollHeight - innerHeight;
    const pct = scrollable > 0 ? (scrollY / scrollable) * 100 : 100;
    byId('progress').style.width = Math.min(100, Math.max(0, pct)) + '%';
  }

  function render() {
    const target = byId(location.hash.slice(1));
    current = target?.closest('article') || pages[0];
    const group = current.dataset.group;
    last[group] = current.id;
    query.value = '';
    for (const page of pages) page.hidden = page !== current;
    for (const button of switches) button.setAttribute('aria-pressed', String(button.dataset.group === group));
    for (const a of contents) {
      a.hidden = a.dataset.group !== group;
      if (a.hash.slice(1) === current.id) a.setAttribute('aria-current', 'page');
      else a.removeAttribute('aria-current');
    }
    const chapterList = pages.filter(page => page.dataset.group === group);
    const n = chapterList.indexOf(current);
    setLink('prev', chapterList[n-1], -1);
    setLink('next', chapterList[n+1], 1);
    document.title = labels.get(current.id) + ' · CharacterBridge 5.0';
    toggleMenu(false);
    search();
    current.focus({preventScroll: true});
    if (target && target !== current && current.contains(target)) target.scrollIntoView();
    else window.scrollTo(0, 0);
    if (!width.matches) {
      const active = toc.querySelector('[aria-current]');
      const side = byId('side');
      if (active.offsetTop < side.scrollTop || active.offsetTop + active.offsetHeight > side.scrollTop + side.clientHeight)
        side.scrollTop = active.offsetTop - side.clientHeight / 2;
    }
    progress();
  }

  for (const button of switches) {
    button.onclick = () => {
      const dest = '#' + last[button.dataset.group];
      if (location.hash === dest) render();
      else location.hash = dest;
    };
  }
  document.addEventListener('click', e => {
    const a = e.target.closest('a');
    if (a && a.getAttribute('href')?.startsWith('#') && a.hash === location.hash && !e.ctrlKey && !e.metaKey) {
      e.preventDefault();
      render();
    }
  });
  window.addEventListener('hashchange', render);
  window.addEventListener('scroll', progress, {passive: true});
  window.addEventListener('resize', progress);

  for (const page of pages) {
    let heading = page;
    for (const node of page.querySelectorAll('h1,h2,h3,p,li,tr,pre')) {
      if (node.matches('h2,h3')) heading = node;
      if (node.matches('li') && node.querySelector('p')) continue;
      const text = (node.matches('tr') ? [...node.cells].map(c => c.textContent).join(' · ') : node.textContent)
        .replace(/\s+/g, ' ').trim();
      if (text) entries.push({page, heading, text, normalized: text.toLowerCase(), isHeading: node.matches('h1,h2,h3')});
    }
  }

  function search() {
    const q = query.value.trim().toLowerCase();
    const count = byId('count');
    toc.hidden = !!q;
    results.hidden = !q;
    results.replaceChildren();
    if (!q) {
      count.textContent = '章节目录';
      return;
    }
    const terms = q.split(/\s+/);
    // Keep the most readable hit per section. Score exact and heading hits first.
    const hits = new Map();
    for (const item of entries) {
      if (!terms.every(t => item.normalized.includes(t))) continue;
      const score = (item.normalized.includes(q) ? 5 : 0) + (item.isHeading ? 2 : 0);
      if (!hits.has(item.heading.id) || hits.get(item.heading.id).score < score)
        hits.set(item.heading.id, {item, score});
    }
    count.textContent = hits.size ? '全部章节 · 命中 ' + hits.size + ' 节' : '没有找到，试试更短的词';
    const list = [...hits.values()].sort((a, b) => b.score - a.score);
    for (const {item} of list) {
      const link = document.createElement('a');
      link.href = '#' + item.heading.id;
      link.textContent = (item.page.dataset.group === 'ai' ? 'AI · ' : '') + labels.get(item.page.id);
      const snippet = document.createElement('small');
      const index = item.normalized.indexOf(terms[0]);
      const start = Math.max(0, index - 18);
      const end = Math.min(item.text.length, index + terms[0].length + 32);
      const mark = document.createElement('mark');
      mark.textContent = item.text.slice(index, index + terms[0].length);
      snippet.append((start ? '…' : '') + item.text.slice(start, index), mark,
                     item.text.slice(index + terms[0].length, end) + (end < item.text.length ? '…' : ''));
      link.append(snippet);
      results.append(link);
    }
  }
  query.oninput = search;
  document.addEventListener('keydown', e => {
    if (e.isComposing || e.ctrlKey || e.altKey || e.metaKey) return;
    if (e.key === '/' && e.target !== query) {
      e.preventDefault();
      if (width.matches) toggleMenu(true);
      query.focus();
      query.select();
    } else if (e.key === 'Escape') {
      if (query.value) {
        query.value = '';
        search();
        query.focus();
      } else {
        toggleMenu(false);
        current.focus({preventScroll: true});
      }
    } else if (e.key === 'Enter' && e.target === query) {
      results.querySelector('a')?.click();
    }
  });

  function selectCode(code) {
    const range = new Range();
    range.selectNodeContents(code);
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
  }
  for (const code of document.querySelectorAll('pre code')) {
    const button = document.createElement('button');
    button.className = 'copy';
    button.textContent = '复制';
    button.onclick = async () => {
      try {
        await navigator.clipboard.writeText(code.textContent);
        button.textContent = '已复制';
      } catch {
        selectCode(code);
        button.textContent = '已选中，请手动复制';
      }
      setTimeout(() => button.textContent = '复制', 2000);
    };
    code.parentNode.append(button);
  }
  root.classList.add('js');
  render();
})();
