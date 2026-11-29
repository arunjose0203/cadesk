import { useState } from 'react'
import { pdfFileName } from '../pdf/export'
import { downloadAsPdfFromHtml } from './htmlPdf'

interface HtmlPreviewProps {
  html: string
  title: string
  className?: string
  style?: React.CSSProperties
}

/**
 * Renders server-generated HTML inside a strict <iframe sandbox> (opaque origin, zero scripts,
 * zero parent-origin access) and exports via the Sprint 70 PDF writer (Sprint 73.3).
 */
export function HtmlPreview({ html, title, className, style }: HtmlPreviewProps) {
  return (
    <iframe
      sandbox=""
      srcDoc={html}
      title={title}
      className={className}
      style={style ?? { width: '100%', height: '100%', border: 0, background: '#fff' }}
    />
  )
}

interface HtmlPreviewModalProps {
  isOpen: boolean
  title: string
  html: string | null
  onClose: () => void
}

/** Shared sandboxed modal wrapper for server-generated HTML previews across audit/compliance desks. */
export function HtmlPreviewModal({ isOpen, title, html, onClose }: HtmlPreviewModalProps) {
  const [pdfErr, setPdfErr] = useState<string | null>(null)
  if (!isOpen || !html) return null

  const handleDownloadPdf = () => {
    setPdfErr(null)
    try {
      downloadAsPdfFromHtml(html, title)
    } catch {
      setPdfErr('Could not build PDF for this document. Please try downloading HTML.')
    }
  }

  const handleDownloadHtml = () => {
    const blob = new Blob([html], { type: 'text/html;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = pdfFileName(title).replace(/\.pdf$/i, '.html')
    document.body.appendChild(a)
    a.click()
    a.remove()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }

  return (
    <div style={{ position: 'fixed', inset: 0, background: 'rgba(15, 23, 42, 0.72)', zIndex: 9999, display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '16px' }}>
      <div style={{ background: '#fff', width: '100%', maxWidth: '1040px', height: '88vh', borderRadius: '10px', overflow: 'hidden', display: 'flex', flexDirection: 'column', boxShadow: '0 25px 50px -12px rgba(0,0,0,0.35)' }}>
        <div style={{ padding: '14px 20px', borderBottom: '1px solid #e2e8f0', display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '12px', background: '#f8fafc' }}>
          <h3 style={{ margin: 0, fontSize: '15px', fontWeight: 700, color: '#0f172a' }}>{title}</h3>
          <div style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
            <button type="button" onClick={handleDownloadPdf} style={{ padding: '6px 12px', background: '#0f766e', color: '#fff', border: 'none', borderRadius: '6px', fontSize: '12px', fontWeight: 600, cursor: 'pointer' }}>
              Download PDF
            </button>
            <button type="button" onClick={handleDownloadHtml} style={{ padding: '6px 12px', background: '#fff', color: '#334155', border: '1px solid #cbd5e1', borderRadius: '6px', fontSize: '12px', fontWeight: 600, cursor: 'pointer' }}>
              Download HTML
            </button>
            <button type="button" onClick={onClose} aria-label="Close preview" style={{ background: 'none', border: 'none', fontSize: '20px', cursor: 'pointer', color: '#64748b', padding: '0 6px' }}>
              ✕
            </button>
          </div>
        </div>
        {pdfErr && <div role="alert" style={{ padding: '8px 20px', background: '#fef2f2', color: '#991b1b', fontSize: '12px' }}>{pdfErr}</div>}
        <div style={{ flex: 1, padding: '12px', background: '#e2e8f0', overflow: 'hidden' }}>
          <HtmlPreview html={html} title={title} style={{ width: '100%', height: '100%', border: 0, borderRadius: '6px', background: '#fff' }} />
        </div>
      </div>
    </div>
  )
}
