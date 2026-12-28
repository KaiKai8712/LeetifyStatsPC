pub const INNER_STATS_OBSERVER_JS: &str = r#"(function(){
  if (window.__leetifyInnerObsInstalled) return;
  window.__leetifyInnerObsInstalled = true;
  function parseMiniCards() {
    try {
      var out = {};
      var cards = document.querySelectorAll('leetify-cs-mini-profile, .mini-profile, [class*="mini-profile"]');
      for (var i = 0; i < cards.length; i++) {
        var el = cards[i];
        var txt = (el.innerText || '').replace(/\s+/g, ' ');
        var a = el.querySelector('a[href*="/app/profile/"]');
        if (!a || !a.href) continue;
        var m = a.href.match(/7656119\d{10}/);
        if (!m) continue;
        var sid = m[0];
        var rec = {};
        var am = txt.match(/Aim[^0-9]{0,12}(\d{1,3})/i); if (am) rec.aim = Math.round(parseFloat(am[1]));
        var um = txt.match(/Util(?:ity)?[^0-9]{0,12}(\d{1,3})/i); if (um) rec.utility = Math.round(parseFloat(um[1]));
        var pm = txt.match(/Positioning[^0-9]{0,12}(\d{1,3})/i); if (pm) rec.positioning = Math.round(parseFloat(pm[1]));
        if (rec.aim || rec.utility || rec.positioning) out[sid] = rec;
      }
      if (Object.keys(out).length && window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(JSON.stringify({ __hostEvent: 'miniProfiles', data: out }));
      }
    } catch (e) {}
  }
  setInterval(parseMiniCards, 2200);
})();"#;

pub const MATCH_TABLE_DOM_SCRAPER_JS: &str = r#"(function(){
  try {
    var out = {};
    function hTxt(el) { return (el ? (el.innerText || el.textContent || '') : '').trim().toLowerCase(); }
    function pNum(el) { if (!el) return null; var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/); return m ? parseFloat(m[0]) : null; }
    var tables = document.querySelectorAll('table');
    for (var t = 0; t < tables.length; t++) {
      var ths = tables[t].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[t].querySelectorAll('tbody tr');
      var iName=-1, iAim=-1, iUtil=-1;
      for (var hi = 0; hi < ths.length; hi++) {
        var h = hTxt(ths[hi]);
        if (iName < 0 && (h.indexOf('player') >= 0 || h.indexOf('name') >= 0)) iName = hi;
        if (iAim < 0 && h === 'aim') iAim = hi;
        if (iUtil < 0 && (h === 'utility' || h === 'util')) iUtil = hi;
      }
      if (iAim < 0 && iUtil < 0) continue;
      for (var ri = 0; ri < trs.length; ri++) {
        var row = trs[ri];
        var tds = row.querySelectorAll('td');
        var aimV = iAim >= 0 && tds.length > iAim ? pNum(tds[iAim]) : null;
        var utilV = iUtil >= 0 && tds.length > iUtil ? pNum(tds[iUtil]) : null;
        if (aimV === null && utilV === null) continue;
        var rec = {};
        if (aimV !== null) rec.aim = Math.round(aimV);
        if (utilV !== null) rec.utility = Math.round(utilV);
        var a = row.querySelector('a[href*="/app/profile/"]');
        if (a && a.href) {
          var sm = a.href.match(/7656119\d{10}/);
          if (sm) out[sm[0]] = rec;
        }
        if (iName >= 0 && tds.length > iName) {
          var nm = (tds[iName].innerText || '').trim().split('\n')[0].trim().toLowerCase();
          if (nm) out['name:' + nm] = rec;
        }
      }
    }
    return JSON.stringify(out);
  } catch (e) { return '{}'; }
})();"#;

pub fn build_external_extractor_js(source_key: &str) -> String {
    let mode_lit = source_key.replace('\'', "");
    format!(
        r#"(function(){{
  try {{
    var mode = '{mode}';
    var title = (document.title || '').toString();
    if (/Just a moment|Attention Required|Cloudflare|Verify you are human/i.test(title)) return JSON.stringify({{_challenge:true}});
    if (document.querySelector('#challenge-running, .cf-turnstile, iframe[src*="challenges.cloudflare"]')) return JSON.stringify({{_challenge:true}});
    function cleanNoise(s) {{
      return String(s || '')
        .replace(/Beats\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Top\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Lvl\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Level\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Last\s+\d+\s+matches/gi, ' ')
        .replace(/Latest\s+\d+\s+matches/gi, ' ')
        .replace(/Next\s+sweep[^,.\n]*/gi, ' ')
        .replace(/\s+/g, ' ').trim();
    }}
    function eloToFcLv(elo) {{
      var e = Number(elo) || 0;
      if (e <= 0) return 0;
      if (e < 501) return 1; if (e < 751) return 2; if (e < 901) return 3; if (e < 1051) return 4;
      if (e < 1201) return 5; if (e < 1351) return 6; if (e < 1531) return 7; if (e < 1751) return 8;
      if (e < 2001) return 9; return 10;
    }}
    function validPrem(v) {{ return v >= 1000 && v <= 45000 && !(v >= 2020 && v <= 2029); }}
    function readCardMetric(reLabel, reVal, minV, maxV, isInt) {{
      var nodes = document.querySelectorAll('div, section, article, li, tr');
      for (var i = 0; i < nodes.length; i++) {{
        var el = nodes[i];
        var raw = (el.innerText || '').trim();
        if (!raw || raw.length > 140) continue;
        if (!reLabel.test(raw)) continue;
        if (el.children.length > 8) continue;
        var cl = cleanNoise(raw);
        var m = cl.match(reVal);
        if (m) {{
          var v = parseFloat(String(m[1]).replace(/[,\s]/g, ''));
          if (!isNaN(v) && v >= minV && v <= maxV) return isInt ? Math.round(v) : v;
        }}
      }}
      return null;
    }}
    var out = {{}};
    var h1 = document.querySelector('h1');
    var name = '';
    if (h1 && h1.innerText) name = h1.innerText.trim().split('\n')[0].trim();
    if (!name) {{
      var og = document.querySelector('meta[property="og:title"]');
      if (og && og.content) name = og.content.replace(/\s*[-|·•].*(csst\.at|cstracker|scope\.gg|cs2).*$/i, '').trim();
    }}
    if (name && name.length >= 2 && name.length <= 48) out.name = name;
    var imgs = document.querySelectorAll('img[src*="steamstatic"], img[src*="steamcdn"], img[src*="avatars"]');
    for (var i = 0; i < imgs.length; i++) {{
      var src = imgs[i].getAttribute('src') || '';
      if (src && src.indexOf('http') === 0) {{ out.avatar = src; break; }}
    }}
    var bodyClean = cleanNoise(document.body ? (document.body.innerText || '') : '');
    var hltv = readCardMetric(/^\s*(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\b/i, /(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\s*[:\-]?\s*(\d\.\d{{2}})/i, 0.30, 2.50, false);
    if (hltv !== null) out.hltvRating = hltv;
    var kd = readCardMetric(/^\s*K\s*\/\s*D(?:\s*ratio)?\b/i, /K\s*\/\s*D(?:\s*ratio)?\s*[:\-]?\s*(\d\.\d{{1,2}})/i, 0.15, 4.00, false);
    if (kd !== null) out.kd = kd;
    var adr = readCardMetric(/^\s*(?:ADR|Damage\s*\/\s*Round|DPR)\b/i, /(?:ADR|Damage\s*\/\s*Round|DPR)\s*[:\-]?\s*(\d{{2,3}}(?:\.\d)?)/i, 20, 165, true);
    if (adr !== null) out.adr = adr;
    var hs = readCardMetric(/^\s*(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\b/i, /(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\s*[:\-]?\s*(\d{{1,3}}(?:\.\d)?)\s*%/i, 1, 100, false);
    if (hs !== null) out.hsPct = Math.round(hs);
    var wrHead = bodyClean.match(/(\d{{1,3}}(?:\.\d)?)\s*%\s*(?:Lifetime\s*)?win\s*rate/i);
    if (wrHead) {{ var wvh = parseFloat(wrHead[1]); if (wvh >= 1 && wvh <= 100) out.winRate = Number(wvh.toFixed(1)); }}
    if (out.winRate === undefined) {{
      var wr = readCardMetric(/\b(?:Win\s*Rate|WR)\b/i, /(?:Win\s*Rate|WR)\s*[:\-]?\s*(\d{{1,3}}(?:\.\d)?)\s*%/i, 1, 100, false);
      if (wr !== null) out.winRate = Number(wr.toFixed(1));
    }}
    var mHead = bodyClean.match(/(\d{{1,2}}[,\s]\d{{3}}|\d{{1,5}})\s*(?:Total\s*)?Matches\b/i);
    if (mHead) {{ var mvh = parseInt(mHead[1].replace(/[,\s]/g, ''), 10); if (mvh >= 1 && mvh <= 25000) out.matches = mvh; }}
    var prem = readCardMetric(/\b(?:Premier|CS\s*Rating)\b/i, /(?:Premier|CS\s*Rating)[^0-9]{{0,18}}(\d{{1,2}}[,\s]\d{{3}}|\d{{4,5}})/i, 1000, 45000, true);
    if (prem !== null && validPrem(prem)) out.premier = prem;
    var pPrem = readCardMetric(/\b(?:Peak|Highest|Max)\s*(?:Premier|CS\s*Rating)\b/i, /(\d{{1,2}}[,\s]\d{{3}}|\d{{4,5}})/, 1000, 45000, true);
    if (pPrem !== null && validPrem(pPrem)) out.peakPremier = pPrem;
    var fElo = readCardMetric(/\bFACEIT\b/i, /\bELO[^0-9]{{0,10}}(\d{{3,4}})\b/i, 300, 5500, true);
    if (fElo !== null) {{ out.faceitElo = fElo; out.faceitLevel = eloToFcLv(fElo); }}
    else {{
      var fLv = readCardMetric(/\bFACEIT\b/i, /FACEIT\s*(?:LVL|Level)\s*[:\-]?\s*(10|[1-9])\b/i, 1, 10, true);
      if (fLv !== null) out.faceitLevel = fLv;
    }}
    var lr = readCardMetric(/\bLeetify(?:\s*Rating)?\b/i, /Leetify(?:\s*Rating)?[^0-9+\-]{{0,12}}([+\-]?\d{{1,2}}(?:\.\d{{1,2}})?)/i, -15, 15, false);
    if (lr !== null) out.leetifyRating = lr;
    var hasNoBan = /\b(?:0|no)\s+(?:vac|game|faceit)?\s*bans?\b/i.test(bodyClean);
    if (!hasNoBan && /\b(?:VAC\s*BANNED|VAC\s*BAN|GAME\s*BAN|FACEIT\s*BAN(?:NED)?)\b/i.test(bodyClean)) out.banned = true;
    if (mode === 'csstat') {{
      function parseSubSite(labelRe) {{
        var nodes = document.querySelectorAll('section, article, div');
        for (var i = 0; i < nodes.length; i++) {{
          var el = nodes[i];
          var raw = (el.innerText || '').trim();
          if (!raw || raw.length < 18 || raw.length > 520) continue;
          if (!labelRe.test(raw)) continue;
          if (el.querySelectorAll('div').length > 18) continue;
          var cl = cleanNoise(raw);
          var sub = {{}};
          var skd = cl.match(/K\s*\/\s*D(?:\s*ratio)?[^0-9]{{0,10}}(\d\.\d{{1,2}})/i);
          if (skd) {{ var v1 = parseFloat(skd[1]); if (v1 >= 0.15 && v1 <= 4.0) sub.kd = v1; }}
          var swr = cl.match(/(?:Win\s*Rate|WR)[^0-9]{{0,10}}(\d{{1,3}}(?:\.\d)?)\s*%/i);
          if (swr) {{ var v2 = parseFloat(swr[1]); if (v2 >= 1 && v2 <= 100) sub.winRate = Number(v2.toFixed(1)); }}
          var shs = cl.match(/(?:HS|Headshot)[^0-9]{{0,10}}(\d{{1,3}}(?:\.\d)?)\s*%/i);
          if (shs) {{ var v3 = parseFloat(shs[1]); if (v3 >= 1 && v3 <= 100) sub.hsPct = Math.round(v3); }}
          var sadr = cl.match(/(?:\bADR\b|DPR)[^0-9]{{0,10}}(\d{{2,3}}(?:\.\d)?)/i);
          if (sadr) {{ var v4 = Math.round(parseFloat(sadr[1])); if (v4 >= 20 && v4 <= 165) sub.adr = v4; }}
          var shltv = cl.match(/(?:HLTV(?:\s*rating)?|Rating)[^0-9]{{0,10}}(\d\.\d{{2}})/i);
          if (shltv) {{ var v5 = parseFloat(shltv[1]); if (v5 >= 0.30 && v5 <= 2.50) sub.hltvRating = v5; }}
          var sp = cl.match(/(?:Premier|CS\s*Rating)[^0-9]{{0,14}}(\d{{1,2}}[,\s]\d{{3}}|\d{{4,5}})/i);
          if (sp) {{ var v6 = parseInt(sp[1].replace(/[,\s]/g, ''), 10); if (validPrem(v6)) sub.premier = v6; }}
          var sfe = cl.match(/\bELO[^0-9]{{0,10}}(\d{{3,4}})\b/i);
          if (sfe) {{ var v7 = parseInt(sfe[1], 10); if (v7 >= 300 && v7 <= 5500) {{ sub.faceitElo = v7; sub.faceitLevel = eloToFcLv(v7); }} }}
          if (Object.keys(sub).length >= 1) return sub;
        }}
        return null;
      }}
      var subCt = parseSubSite(/cstracker/i); if (subCt) out.sub_cstracker = subCt;
      var subSc = parseSubSite(/scope\.gg|\bscope\b/i); if (subSc) out.sub_scope = subSc;
    }}
    return JSON.stringify(out);
  }} catch (e) {{ return '{{}}'; }}
}})();"#,
        mode = mode_lit
    )
}
