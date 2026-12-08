import React, { useMemo, useState } from 'react';
import Icon from './Icons';
import { safeHttpUrl } from '../utils/safety';

const ALLOWED_TAGS = new Set([
  'div', 'section', 'article', 'header', 'footer',
  'h1', 'h2', 'h3', 'h4', 'p', 'br', 'hr',
  'strong', 'b', 'em', 'i', 'u', 'span', 'a',
  'ul', 'ol', 'li', 'blockquote', 'code', 'pre',
  'table', 'thead', 'tbody', 'tr', 'th', 'td'
]);

const SAFE_COLOR_RE = /^(#[0-9a-fA-F]{3,8}|rgb\(\s*\d+\s*,\s*\d+\s*,\s*\d+\s*\)|[a-zA-Z]{3,20})$/;
const SAFE_LEN_RE = /^(\d+(\.\d+)?(px|em|rem|%)|auto|0)$/;

function parseSafeInlineStyle(styleAttr) {
  if (!styleAttr || typeof styleAttr !== 'string') return undefined;
  const out = {};
  const decls = styleAttr.split(';');
  for (const decl of decls) {
    const colon = decl.indexOf(':');
    if (colon <= 0) continue;
    const prop = decl.slice(0, colon).trim().toLowerCase();
    const val = decl.slice(colon + 1).trim();
    if (!val || /url\(|expression\(|javascript:/i.test(val)) continue;

    switch (prop) {
      case 'color':
        if (SAFE_COLOR_RE.test(val)) out.color = val;
        break;
      case 'background':
      case 'background-color':
        if (SAFE_COLOR_RE.test(val)) out.backgroundColor = val;
        break;
      case 'font-weight':
        if (/^(normal|bold|bolder|lighter|[1-9]00)$/.test(val)) out.fontWeight = val;
        break;
      case 'font-size':
        if (SAFE_LEN_RE.test(val)) out.fontSize = val;
        break;
      case 'text-align':
        if (/^(left|center|right)$/.test(val)) out.textAlign = val;
        break;
      case 'border-radius':
        if (SAFE_LEN_RE.test(val)) out.borderRadius = val;
        break;
      case 'padding':
      case 'margin':
        if (/^(\d+(px|em|rem|%)|auto|0)(\s+(\d+(px|em|rem|%)|auto|0)){0,3}$/.test(val)) {
          out[prop] = val;
        }
        break;
      case 'border':
        if (/^\d+px\s+solid\s+#[0-9a-fA-F]{3,8}$/.test(val)) out.border = val;
        break;
      default:
        break;
    }
  }
  return Object.keys(out).length > 0 ? out : undefined;
}

function renderDomNode(node, key) {
  if (!node) return null;
  if (node.nodeType === 3) {
    return node.textContent;
  }
  if (node.nodeType !== 1) return null;

  const tag = node.tagName.toLowerCase();
  if (tag === 'script' || tag === 'style' || tag === 'iframe' || tag === 'object' || tag === 'embed') {
    return null;
  }

  const children = Array.from(node.childNodes).map((child, idx) => renderDomNode(child, `${key}-${idx}`));

  if (!ALLOWED_TAGS.has(tag)) {
    return <React.Fragment key={key}>{children}</React.Fragment>;
  }

  const safeStyle = parseSafeInlineStyle(node.getAttribute('style'));

  if (tag === 'br') return <br key={key} />;
  if (tag === 'hr') return <hr key={key} style={{ border: 'none', borderTop: '1px solid #e2e8f0', margin: '10px 0' }} />;

  if (tag === 'a') {
    const href = safeHttpUrl(node.getAttribute('href'));
    if (!href) {
      return <span key={key} style={{ textDecoration: 'underline', ...safeStyle }}>{children}</span>;
    }
    return (
      <a
        key={key}
        href={href}
        target="_blank"
        rel="noopener noreferrer"
        style={{ color: '#0f766e', fontWeight: 600, ...safeStyle }}
      >
        {children}
      </a>
    );
  }

  const Tag = tag;
  return (
    <Tag key={key} style={safeStyle}>
      {children}
    </Tag>
  );
}

/**
 * Pure React email template previewer with DOMParser sanitization (zero iframe, zero dangerouslySetInnerHTML).
 */
export default function EmailPreviewCard({
  subject = '',
  html = '',
  recipientName = '',
  recipientEmail = '',
  provider = 'DryRun',
  sentAtLabel = '',
  minHeight = 260
}) {
  const [viewMode, setViewMode] = useState('visual');

  const renderedNodes = useMemo(() => {
    if (!html || typeof window === 'undefined' || typeof DOMParser === 'undefined') {
      return null;
    }
    try {
      const parser = new DOMParser();
      const doc = parser.parseFromString(String(html), 'text/html');
      return Array.from(doc.body.childNodes).map((n, idx) => renderDomNode(n, `em-${idx}`));
    } catch {
      return [<p key="fallback">{String(html).replace(/<[^>]+>/g, ' ')}</p>];
    }
  }, [html]);

  return (
    <div style={{ border: '1px solid var(--border)', borderRadius: 12, overflow: 'hidden', background: '#fff' }}>
      <div
        style={{
          padding: '10px 14px',
          background: '#f8fafc',
          borderBottom: '1px solid var(--border)',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 10,
          flexWrap: 'wrap'
        }}
      >
        <div style={{ minWidth: 0, flex: 1 }}>
          <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
            <span className="badge primary" style={{ marginRight: 6 }}>{provider}</span>
            {recipientName ? (
              <span>
                Tới: <strong>{recipientName}</strong> ({recipientEmail})
              </span>
            ) : (
              <span>Xem trước cấu trúc Email React thuần</span>
            )}
            {sentAtLabel && <span className="mono" style={{ marginLeft: 8 }}>· {sentAtLabel}</span>}
          </div>
          <div style={{ fontWeight: 700, fontSize: 13.2, color: 'var(--text)', marginTop: 4 }}>
            {subject || 'Chưa có tiêu đề'}
          </div>
        </div>

        <div className="row" style={{ gap: 4 }}>
          <button
            type="button"
            className={`btn xs ${viewMode === 'visual' ? '' : 'ghost'}`}
            onClick={() => setViewMode('visual')}
          >
            <Icon name="eye" size={12} />
            <span>Bản dựng</span>
          </button>
          <button
            type="button"
            className={`btn xs ${viewMode === 'source' ? '' : 'ghost'}`}
            onClick={() => setViewMode('source')}
          >
            <span>Mã HTML</span>
          </button>
        </div>
      </div>

      {viewMode === 'visual' ? (
        <div
          style={{
            padding: 16,
            minHeight,
            maxHeight: 360,
            overflowY: 'auto',
            background: '#ffffff',
            color: '#0f172a',
            fontSize: 13,
            lineHeight: 1.55
          }}
        >
          {renderedNodes || <span className="muted">Chưa có nội dung email.</span>}
        </div>
      ) : (
        <pre
          className="console-pre"
          style={{
            margin: 0,
            borderRadius: 0,
            minHeight,
            maxHeight: 360,
            overflowY: 'auto',
            background: '#0f172a',
            color: '#a7f3d0',
            fontSize: 11.5
          }}
        >
          {html}
        </pre>
      )}
    </div>
  );
}
