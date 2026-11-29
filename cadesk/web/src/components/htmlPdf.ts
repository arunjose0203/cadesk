import { downloadPdf, makePdf, pdfFileName } from '../pdf/export'

export function downloadAsPdfFromHtml(html: string, title: string) {
  const bytes = makePdf(html, { title })
  downloadPdf(bytes, pdfFileName(title))
}
