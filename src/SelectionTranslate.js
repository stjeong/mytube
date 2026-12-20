// 선택 영역을 블록(문단) 단위로 나눠, 요소 구조는 그대로 두고 텍스트 노드의 글자만 바꾼다.
// - segment: 한 블록(또는 줄) 안의 연속된 텍스트. 번역 단위.
// - run: segment 안에서 텍스트 노드 하나에 해당하는 조각. 링크/굵은 글씨 경계마다 나뉜다.
(function () {
    if (window.__myTubeTr && window.__myTubeTr.version === 2) return;

    var SKIP = /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE|TEXTAREA|INPUT|SELECT|PRE|SVG|MATH)$/i;
    var LOCKED = 'code,kbd,samp,var,[translate="no"],.notranslate';
    var sessions = {};
    var seq = 0;

    function isInline(el) {
        var d = getComputedStyle(el).display;
        return d === 'contents' || d === 'inline' || d === 'inline-block' || d.indexOf('ruby') === 0;
    }

    function blockOf(node) {
        var el = node.parentElement;
        while (el && el.parentElement && isInline(el)) el = el.parentElement;
        return el;
    }

    // URL, @핸들, #태그를 뺀 나머지에 한글이 아닌 글자로 된 단어가 있어야 번역 대상이다.
    function needsTranslation(text) {
        var rest = text
            .replace(/(?:https?:\/\/|www\.)\S+/gi, ' ')
            .replace(/[@#][\p{L}\p{N}_.\-]+/gu, ' ')
            .replace(/\p{Script=Hangul}+/gu, ' ');
        return /\p{L}{2,}|[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u.test(rest);
    }

    function collect(range) {
        var root = range.commonAncestorContainer;
        if (root.nodeType !== Node.ELEMENT_NODE) root = root.parentElement;
        if (!root) return [];

        var walker = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
            acceptNode: function (n) {
                if (!range.intersectsNode(n)) return NodeFilter.FILTER_REJECT;
                if (n.nodeType === Node.ELEMENT_NODE &&
                    (SKIP.test(n.tagName) || getComputedStyle(n).display === 'none')) return NodeFilter.FILTER_REJECT;
                return NodeFilter.FILTER_ACCEPT;
            }
        });

        var segments = [], current = null, lastBlock = null;
        function add(node, start, end, locked) {
            if (end <= start) return;
            if (!current) segments.push(current = []);
            current.push({ node: node, start: start, end: end, locked: locked });
        }

        for (var n = walker.nextNode(); n; n = walker.nextNode()) {
            if (n.nodeType === Node.ELEMENT_NODE) {
                // 줄바꿈과 블록 경계에서 문단을 끊는다.
                if (n.tagName === 'BR' || !isInline(n)) current = null;
                continue;
            }

            var block = blockOf(n);
            if (block !== lastBlock) { current = null; lastBlock = block; }

            var style = getComputedStyle(n.parentElement);
            if (style.visibility !== 'visible') continue;

            var start = n === range.startContainer ? range.startOffset : 0;
            var end = n === range.endContainer ? range.endOffset : n.data.length;
            var locked = !!n.parentElement.closest(LOCKED);

            // pre-wrap 등(유튜브 설명/댓글)은 텍스트 안의 개행이 실제 줄이므로 줄마다 끊는다.
            if (/^(pre|pre-wrap|pre-line|break-spaces)$/.test(style.whiteSpace)) {
                var pos = start;
                for (var nl = n.data.indexOf('\n', pos); nl >= 0 && nl < end; nl = n.data.indexOf('\n', pos)) {
                    add(n, pos, nl, locked);
                    current = null;
                    pos = nl + 1;
                }
                add(n, pos, end, locked);
            } else {
                add(n, start, end, locked);
            }
        }
        return segments;
    }

    // 문단 양끝의 공백은 번역에 맡기지 않고 원래대로 남긴다.
    function trimEdges(runs) {
        while (runs.length) {
            var f = runs[0];
            while (f.start < f.end && /\s/.test(f.node.data[f.start])) f.start++;
            if (f.start < f.end) break;
            runs.shift();
        }
        while (runs.length) {
            var l = runs[runs.length - 1];
            while (l.end > l.start && /\s/.test(l.node.data[l.end - 1])) l.end--;
            if (l.end > l.start) break;
            runs.pop();
        }
        return runs;
    }

    function textOf(run) {
        return run.node.data.slice(run.start, run.end).replace(/\s+/g, ' ');
    }

    function capture() {
        var id = 's' + (++seq);
        var sel = window.getSelection();
        if (sel && sel.rangeCount > 0 && !sel.isCollapsed) {
            var segments = collect(sel.getRangeAt(0)).map(trimEdges).filter(function (runs) {
                return needsTranslation(runs.filter(function (r) { return !r.locked; }).map(textOf).join(''));
            });

            // 노드별 원문과 조각 목록. 한 노드에 여러 조각이 있어도 원문 기준으로 다시 조립한다.
            var nodes = new Map();
            segments.forEach(function (runs) {
                runs.forEach(function (r) {
                    var state = nodes.get(r.node);
                    if (!state) nodes.set(r.node, state = { original: r.node.data, written: r.node.data, runs: [] });
                    state.runs.push(r);
                });
            });
            sessions[id] = { segments: segments, nodes: nodes };
            document.documentElement.style.cursor = 'progress';
            return {
                id: id, kind: 'blocks',
                segments: segments.map(function (runs, i) {
                    return { id: i, runs: runs.map(function (r, j) { return { id: j, text: textOf(r), locked: r.locked }; }) };
                })
            };
        }

        var el = document.activeElement;
        if (el && (el.tagName === 'TEXTAREA' || el.tagName === 'INPUT') &&
            typeof el.selectionStart === 'number' && el.selectionEnd > el.selectionStart) {
            sessions[id] = { el: el, start: el.selectionStart, end: el.selectionEnd, value: el.value };
            document.documentElement.style.cursor = 'progress';
            return { id: id, kind: 'input', segments: [] };
        }
        return { id: '', kind: 'none', segments: [] };
    }

    // 번역된 segment들을 적용하고 실제로 바꾼 개수를 돌려준다. results: [{ id, runs: [문자열] }]
    function apply(id, results) {
        var s = sessions[id];
        if (!s || !s.segments) return 0;
        var applied = 0;
        results.forEach(function (result) {
            var runs = s.segments[result.id];
            if (!runs || runs.length !== result.runs.length) return;
            // 그 사이 페이지가 다시 그려졌거나 글이 바뀌었으면 건드리지 않는다.
            var intact = runs.every(function (r) {
                return r.node.isConnected && r.node.data === s.nodes.get(r.node).written;
            });
            if (!intact) return;

            runs.forEach(function (r, i) { if (!r.locked) r.translated = result.runs[i]; });
            new Set(runs.map(function (r) { return r.node; })).forEach(function (node) {
                var state = s.nodes.get(node), out = '', pos = 0;
                state.runs.forEach(function (r) {
                    out += state.original.slice(pos, r.start);
                    out += r.translated === undefined ? state.original.slice(r.start, r.end) : r.translated;
                    pos = r.end;
                });
                out += state.original.slice(pos);
                state.written = out;
                if (node.data !== out) node.data = out;
            });
            applied++;
        });
        return applied;
    }

    function applyInput(id, text) {
        var s = sessions[id];
        if (!s || !s.el || !s.el.isConnected || s.el.value !== s.value) return false;
        s.el.setRangeText(text, s.start, s.end, 'end');
        s.el.dispatchEvent(new Event('input', { bubbles: true }));
        return true;
    }

    function finish(id) {
        delete sessions[id];
        if (Object.keys(sessions).length === 0) document.documentElement.style.cursor = '';
    }

    window.__myTubeTr = { version: 2, capture: capture, apply: apply, applyInput: applyInput, finish: finish };
})();
