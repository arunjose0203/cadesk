import { useCallback, useEffect, useState, type FormEvent } from 'react'
import QRCode from 'qrcode'
import {
  api, eInvoicingApi, friendlyErrorMessage, E_INVOICE_DOC_TYPES,
  type Client, type ClientPage, type EInvoiceDto, type EInvoicingSummaryDto, type EWayBillDto, type IrpResponseResult,
  type PrepareEInvoiceRequest, type PrepareEWayBillRequest,
} from './api'
import { download } from './gst/vault'
import EInvoiceForm from './einvoicing/EInvoiceForm'
import EWayBillForm from './einvoicing/EWayBillForm'
import { blankEWayBill, blankInvoice, eWayBillFrom, fromPortalTime, inr, num, showDate, showTime } from './einvoicing/drafts'
import { Field, Row } from './einvoicing/fields'

type Tab = 'invoices' | 'ewaybills'
type Panel =
  | { kind: 'invoice'; id?: string; initial: PrepareEInvoiceRequest }
  | { kind: 'ewb'; id?: string; initial: PrepareEWayBillRequest }
  | { kind: 'import' }
  | { kind: 'irn' | 'cancel' | 'qr'; invoice: EInvoiceDto }
  | { kind: 'number' | 'vehicle' | 'cancelEwb'; bill: EWayBillDto }

const INVOICE_STATUS = { 1: ['pending', 'Draft'], 2: ['done', 'Registered'], 3: ['overdue', 'Cancelled'], 4: ['overdue', 'Failed'] } as const
const EWB_STATUS = { 1: ['done', 'Active'], 2: ['done', 'Active'], 3: ['overdue', 'Cancelled'], 4: ['overdue', 'Expired'], 5: ['pending', 'Draft'] } as const
const IRN_REASONS = ['Duplicate', 'Data entry mistake', 'Order cancelled', 'Others']

/** One small form for everything copied from the portal. */
function PortalForm({ title, note, fields, submit, onSubmit, onClose }: {
  title: string
  note: string
  fields: { name: string; label: string; type?: string; options?: string[]; required?: boolean; wide?: boolean }[]
  submit: string
  onSubmit: (v: Record<string, string>) => Promise<void>
  onClose: () => void
}) {
  const [v, setV] = useState<Record<string, string>>(() => Object.fromEntries(fields.map(f => [f.name, f.options?.[0] ?? ''])))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true); setError(null)
    try { await onSubmit(v) } catch (err) { setError(friendlyErrorMessage(err)) } finally { setBusy(false) }
  }
  return (
    <form className="card" onSubmit={save} aria-label={title}>
      <h2>{title}</h2>
      <p className="small muted">{note}</p>
      <Row>
        {fields.map(f => (
          <Field key={f.name} label={f.label + (f.required ? '' : ' (optional)')} width={f.wide ? 420 : 190}>
            {f.options
              ? <select value={v[f.name]} onChange={e => setV({ ...v, [f.name]: e.target.value })}>{f.options.map(o => <option key={o}>{o}</option>)}</select>
              : <input type={f.type ?? 'text'} required={f.required} value={v[f.name]} onChange={e => setV({ ...v, [f.name]: e.target.value })} />}
          </Field>
        ))}
      </Row>
      {error && <p className="notice small" role="alert">{error}</p>}
      <div className="row">
        <button type="submit" disabled={busy}>{busy ? 'Saving…' : submit}</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </form>
  )
}

function ImportPanel({ onDone, onClose }: { onDone: () => void; onClose: () => void }) {
  const [text, setText] = useState('')
  const [results, setResults] = useState<IrpResponseResult[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const run = async () => {
    setError(null)
    try { setResults(await eInvoicingApi.importPortalResponse(text)); onDone() } catch (e) { setError(friendlyErrorMessage(e)) }
  }
  return (
    <section className="card" aria-label="Import the portal's response">
      <h2>Import the portal's response</h2>
      <p className="small muted">Choose the JSON file the e-invoice portal gave you, or paste it. Each IRN is matched to its draft; anything that does not belong here is left out.</p>
      <input type="file" accept=".json,application/json,text/plain" aria-label="Response file" onChange={e => { void e.target.files?.[0]?.text().then(setText); e.target.value = '' }} />
      <textarea aria-label="Response text" rows={6} style={{ width: '100%', margin: '10px 0', fontFamily: 'monospace' }} value={text} onChange={e => setText(e.target.value)} />
      {error && <p className="notice small" role="alert">{error}</p>}
      {results && (
        <table>
          <thead><tr><th>Document</th><th>IRN</th><th>Result</th></tr></thead>
          <tbody>{results.map((r, i) => <tr key={i}><td>{r.docNumber ?? '–'}</td><td className="mono">{r.irn?.slice(0, 16)}…</td><td><span className={`tag ${r.recorded ? 'done' : 'pending'}`}>{r.recorded ? 'Recorded' : 'Skipped'}</span> {r.message}</td></tr>)}</tbody>
        </table>
      )}
      <div className="row" style={{ marginTop: 10 }}>
        <button disabled={!text.trim()} onClick={() => void run()}>Import</button>
        <button className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  )
}

function QrPanel({ invoice, onClose }: { invoice: EInvoiceDto; onClose: () => void }) {
  const [src, setSrc] = useState<string | null>(null)
  useEffect(() => {
    if (!invoice.signedQrCode) return
    QRCode.toDataURL(invoice.signedQrCode, { errorCorrectionLevel: 'L', width: 420, margin: 2 }).then(setSrc).catch(() => setSrc(null))
  }, [invoice.signedQrCode])
  return (
    <section className="card" aria-label={`Registration details of ${invoice.docNumber}`}>
      <h2>{invoice.docNumber}</h2>
      <div className="row" style={{ gap: 24, alignItems: 'flex-start', flexWrap: 'wrap' }}>
        {src && <img src={src} alt={`Signed QR code of ${invoice.docNumber}`} width={260} height={260} />}
        <dl className="small" style={{ flex: '1 1 320px', overflowWrap: 'anywhere' }}>
          <dt className="muted">IRN</dt><dd className="mono">{invoice.irn}</dd>
          <dt className="muted">Acknowledgement</dt><dd>{invoice.ackNo}, {showTime(invoice.ackDate)}</dd>
          {invoice.status === 3 && <><dt className="muted">Cancelled</dt><dd>{showTime(invoice.cancelledAt)}: {invoice.cancelReason}</dd></>}
        </dl>
      </div>
      <p className="small muted">
        {invoice.signedQrCode
          ? 'Print this QR code on the invoice. CaDesk checked that it is for this invoice; to check the portal\'s signature, scan it with the GSTN e-Invoice QR app.'
          : 'The signed QR code was not recorded. Take it from the portal: it must be printed on the invoice.'}
      </p>
      <div className="row">
        {src && <button onClick={() => { const a = document.createElement('a'); a.href = src; a.download = `QR_${invoice.docNumber.replace(/[^A-Za-z0-9-]/g, '-')}.png`; a.click() }}>Download QR image</button>}
        <button className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  )
}

/* E-invoices and e-way bills through the portals' own bulk upload. CaDesk prepares and checks the file;
   IRNs, acknowledgements, QR codes and e-way bill numbers come only from the portals. */
export function EInvoicingPage({ can }: { can?: (p: string) => boolean }) {
  const canEdit = can?.('einvoice.generate') ?? true
  const canCancel = can?.('einvoice.cancel') ?? true
  const [tab, setTab] = useState<Tab>('invoices')
  const [clients, setClients] = useState<Client[]>([])
  const [clientId, setClientId] = useState('')
  const [summary, setSummary] = useState<EInvoicingSummaryDto | null>(null)
  const [invoices, setInvoices] = useState<EInvoiceDto[]>([])
  const [bills, setBills] = useState<EWayBillDto[]>([])
  const [chosen, setChosen] = useState<string[]>([])
  const [panel, setPanel] = useState<Panel | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)

  const load = useCallback(async () => {
    try {
      const [s, i, b] = await Promise.all([eInvoicingApi.getSummary(clientId), eInvoicingApi.getInvoices(clientId), eInvoicingApi.getEWayBills(clientId)])
      setSummary(s); setInvoices(i); setBills(b); setChosen([])
    } catch (e) { setError(friendlyErrorMessage(e, 'The documents could not be loaded.')) }
  }, [clientId])

  useEffect(() => {
    api<ClientPage>('/api/clients?take=500').then(r => setClients(r.items.filter(c => c.isActive))).catch(() => setError('Clients could not be loaded. Refresh the page to try again.'))
  }, [])
  useEffect(() => { void load() }, [load])

  const client = clients.find(c => c.id === clientId)
  const done = (text: string) => { setPanel(null); setError(null); setMessage(text); void load() }
  const attempt = async (work: () => Promise<void>) => {
    setError(null); setMessage(null)
    try { await work() } catch (e) { setError(friendlyErrorMessage(e)) }
  }
  const open = (p: Panel) => { setMessage(null); setError(null); setPanel(p); window.scrollTo({ top: 0 }) }

  const newInvoice = () => attempt(async () => {
    if (!client) return
    // the seller's address is the same every time
    const last = invoices.find(i => i.hasDetails)
    const seller = last ? (await eInvoicingApi.getInvoiceDetails(last.id)).seller : undefined
    open({ kind: 'invoice', initial: blankInvoice(client, seller) })
  })
  const editInvoice = (i: EInvoiceDto) => attempt(async () => {
    const owner = clients.find(c => c.id === i.clientId)
    if (i.hasDetails) open({ kind: 'invoice', id: i.id, initial: await eInvoicingApi.getInvoiceDetails(i.id) })
    else if (owner) open({ kind: 'invoice', id: i.id, initial: { ...blankInvoice(owner), docType: i.docType, docNumber: i.docNumber, docDate: i.docDate.slice(0, 10), supplyType: i.supplyType } })
  })
  const editBill = (b: EWayBillDto) => attempt(async () => {
    const owner = clients.find(c => c.id === b.clientId)
    if (b.hasDetails) open({ kind: 'ewb', id: b.id, initial: await eInvoicingApi.getEWayBillDetails(b.id) })
    else if (owner) open({ kind: 'ewb', id: b.id, initial: { ...blankEWayBill(owner), docNumber: b.docNumber, docDate: b.docDate.slice(0, 10) } })
  })
  const makeFile = () => attempt(async () => {
    const file = tab === 'invoices' ? await eInvoicingApi.invoiceFile(chosen) : await eInvoicingApi.eWayBillFile(chosen)
    download(file.fileName, file.content, 'application/json')
    setMessage(tab === 'invoices'
      ? `${file.fileName} has ${file.count} document${file.count === 1 ? '' : 's'}. Upload it at einvoice1.gst.gov.in, then import the response here.`
      : `${file.fileName} has ${file.count} e-way bill${file.count === 1 ? '' : 's'}. Upload it at ewaybillgst.gov.in, then enter the numbers it gives.`)
  })
  const drafts = tab === 'invoices' ? invoices.filter(i => i.status === 1 && i.hasDetails).map(i => i.id) : bills.filter(b => b.status === 5 && b.hasDetails).map(b => b.id)
  const toggle = (id: string) => setChosen(c => (c.includes(id) ? c.filter(x => x !== id) : [...c, id]))
  const pick = (id: string, name: string) => (drafts.includes(id) ? <input type="checkbox" aria-label={`Choose ${name}`} checked={chosen.includes(id)} onChange={() => toggle(id)} /> : null)
  const pickAll = <th style={{ width: 30 }}>{drafts.length > 0 && <input type="checkbox" aria-label="Choose all drafts" checked={chosen.length === drafts.length} onChange={() => setChosen(chosen.length === drafts.length ? [] : drafts)} />}</th>

  return (
    <>
      <section className="card">
        <div className="row spread" style={{ alignItems: 'flex-start' }}>
          <h2>E-invoices and e-way bills</h2>
          <div className="tabs" role="tablist" style={{ margin: 0 }}>
            <button role="tab" aria-selected={tab === 'invoices'} className={tab === 'invoices' ? 'active' : ''} onClick={() => { setTab('invoices'); setPanel(null); setChosen([]) }}>E-invoices</button>
            <button role="tab" aria-selected={tab === 'ewaybills'} className={tab === 'ewaybills' ? 'active' : ''} onClick={() => { setTab('ewaybills'); setPanel(null); setChosen([]) }}>E-way bills</button>
          </div>
        </div>
        <p className="muted" style={{ maxWidth: 780 }}>
          {tab === 'invoices'
            ? <>1. Enter the documents. 2. Make the file and upload it on the e-invoice portal (Bulk Upload). 3. Import the portal's response: the IRN, acknowledgement and signed QR code are recorded here.</>
            : <>1. Enter the consignment. 2. Make the file and upload it on the e-way bill portal (Generate Bulk). 3. Enter the 12-digit number it gives. CaDesk then watches the validity.</>}
          {' '}Nothing is registered until the portal accepts it.
        </p>
        <Row>
          <Field label="Client" width={280}>
            <select value={clientId} onChange={e => { setClientId(e.target.value); setPanel(null) }}>
              <option value="">All clients</option>
              {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </Field>
          {canEdit && (
            <div className="row" style={{ flex: '3 1 0' }}>
              {tab === 'invoices'
                ? <button disabled={!client} title={client ? undefined : 'Choose a client first'} onClick={() => void newInvoice()}>New e-invoice</button>
                : <button disabled={!client} title={client ? undefined : 'Choose a client first'} onClick={() => client && open({ kind: 'ewb', initial: blankEWayBill(client) })}>New e-way bill</button>}
              <button className="ghost" disabled={chosen.length === 0} onClick={() => void makeFile()}>Make upload file{chosen.length ? ` (${chosen.length})` : ''}</button>
              {tab === 'invoices' && <button className="ghost" onClick={() => open({ kind: 'import' })}>Import portal response</button>}
            </div>
          )}
        </Row>
        {summary && (
          <p className="small" style={{ marginBottom: 0 }}>
            {tab === 'invoices'
              ? <><b>{summary.draftEInvoices}</b> to upload · <b>{summary.activeIrnCount}</b> registered, {inr.format(summary.totalEInvoicedValue)} · <b>{summary.cancelledIrnCount}</b> cancelled</>
              : <><b>{summary.draftEWayBills}</b> to upload · <b>{summary.activeEWayBills}</b> active, {inr.format(summary.totalEwbValue)} · <b>{summary.expiringSoonEwbCount}</b> expiring within 24 hours</>}
          </p>
        )}
        {message && <p className="small" role="status">{message}</p>}
        {error && <p className="notice small" role="alert">{error}</p>}
      </section>

      {panel?.kind === 'invoice' && <EInvoiceForm key={panel.id ?? 'new'} initial={panel.initial} id={panel.id} earlier={invoices} onClose={() => setPanel(null)} onSaved={d => done(`${d.docNumber} saved, total ${inr.format(d.totalInvoiceValue)}. Choose it and make the upload file.`)} />}
      {panel?.kind === 'ewb' && <EWayBillForm key={panel.id ?? 'new'} initial={panel.initial} id={panel.id} onClose={() => setPanel(null)} onSaved={d => { setTab('ewaybills'); done(`E-way bill for ${d.docNumber} saved, total ${inr.format(d.totalValue)}. Choose it and make the upload file.`) }} />}
      {panel?.kind === 'import' && <ImportPanel onDone={() => void load()} onClose={() => setPanel(null)} />}
      {panel?.kind === 'qr' && <QrPanel invoice={panel.invoice} onClose={() => setPanel(null)} />}
      {panel?.kind === 'irn' && (
        <PortalForm key={panel.invoice.id} title={`Portal details for ${panel.invoice.docNumber}`} note="Copy these from the e-invoice portal. The IRN is checked against this document before it is saved." submit="Record" onClose={() => setPanel(null)}
          fields={[{ name: 'irn', label: 'IRN', required: true, wide: true }, { name: 'ackNo', label: 'Acknowledgement number', required: true }, { name: 'ackDate', label: 'Acknowledgement date and time', type: 'datetime-local', required: true }, { name: 'qr', label: 'Signed QR code text', wide: true }]}
          onSubmit={async v => { await eInvoicingApi.recordIrn(panel.invoice.id, { irn: v.irn, ackNo: v.ackNo, ackDate: fromPortalTime(v.ackDate), signedQrCode: v.qr || undefined }); done(`${panel.invoice.docNumber} is registered.`) }} />
      )}
      {panel?.kind === 'cancel' && (
        <PortalForm key={panel.invoice.id} title={`Record cancellation of ${panel.invoice.docNumber}`} note="Cancel the IRN on the e-invoice portal first; it allows this for 24 hours. This only records it here." submit="Record cancellation" onClose={() => setPanel(null)}
          fields={[{ name: 'reason', label: 'Reason', options: IRN_REASONS, required: true }, { name: 'remarks', label: 'Remarks' }, { name: 'at', label: 'Cancelled at, if not now', type: 'datetime-local' }]}
          onSubmit={async v => { await eInvoicingApi.cancelInvoice(panel.invoice.id, { reason: v.reason, remarks: v.remarks || undefined, cancelledAt: v.at ? fromPortalTime(v.at) : undefined }); done(`${panel.invoice.docNumber} is marked cancelled.`) }} />
      )}
      {panel?.kind === 'number' && (
        <PortalForm key={panel.bill.id} title={`E-way bill number for ${panel.bill.docNumber}`} note="Copy these from the e-way bill portal. If you leave the validity empty, it is worked out from the distance under Rule 138(10)." submit="Record" onClose={() => setPanel(null)}
          fields={[{ name: 'number', label: 'E-way bill number', required: true }, { name: 'at', label: 'Generated at', type: 'datetime-local', required: true }, { name: 'until', label: 'Valid until', type: 'datetime-local' }]}
          onSubmit={async v => { await eInvoicingApi.recordEwbNumber(panel.bill.id, { ewbNumber: v.number, ewbDate: fromPortalTime(v.at), validUntil: v.until ? fromPortalTime(v.until) : undefined }); done(`E-way bill recorded for ${panel.bill.docNumber}.`) }} />
      )}
      {panel?.kind === 'vehicle' && (
        <PortalForm key={panel.bill.id} title={`Vehicle for e-way bill ${panel.bill.ewbNumber}`} note="Update Part B or extend the validity on the e-way bill portal first. This records it here." submit="Record" onClose={() => setPanel(null)}
          fields={[{ name: 'vehicle', label: 'Vehicle number', required: true }, { name: 'reason', label: 'Reason', options: ['First time', 'Transhipment', 'Breakdown', 'Validity extended', 'Others'], required: true }, { name: 'transporter', label: 'Transporter ID' }, { name: 'until', label: 'New validity shown on the portal', type: 'datetime-local' }]}
          onSubmit={async v => { await eInvoicingApi.updateVehicle(panel.bill.id, { vehicleNumber: v.vehicle, reason: v.reason, transporterId: v.transporter || undefined, validUntil: v.until ? fromPortalTime(v.until) : undefined }); done('Vehicle recorded.') }} />
      )}
      {panel?.kind === 'cancelEwb' && (
        <PortalForm key={panel.bill.id} title={`Record cancellation of e-way bill ${panel.bill.ewbNumber}`} note="Cancel it on the e-way bill portal first; it allows this for 24 hours. This only records it here." submit="Record cancellation" onClose={() => setPanel(null)}
          fields={[{ name: 'reason', label: 'Reason', options: IRN_REASONS, required: true }, { name: 'at', label: 'Cancelled at, if not now', type: 'datetime-local' }]}
          onSubmit={async v => { await eInvoicingApi.cancelEWayBill(panel.bill.id, { reason: v.reason, cancelledAt: v.at ? fromPortalTime(v.at) : undefined }); done('E-way bill marked cancelled.') }} />
      )}

      <section className="card" style={{ position: 'relative', overflowX: 'auto' }}>
        {tab === 'invoices' ? (
          invoices.length === 0 ? <p className="muted">No e-invoices yet. Choose a client and add the first one.</p> : (
            <table>
              <thead><tr>{pickAll}<th>Document</th><th>Buyer</th><th style={num}>Total</th><th>Status</th><th>IRN</th><th>Actions</th></tr></thead>
              <tbody>
                {invoices.map(i => (
                  <tr key={i.id}>
                    <td>{pick(i.id, i.docNumber)}</td>
                    <td><b>{i.docNumber}</b><br /><span className="small muted">{E_INVOICE_DOC_TYPES[i.docType]}, {showDate(i.docDate)}{clientId ? '' : `, ${i.clientName}`}</span></td>
                    <td>{i.recipientLegalName}<br /><span className="small muted mono">{i.recipientGstin}</span></td>
                    <td style={num}>{inr.format(i.totalInvoiceValue)}</td>
                    <td><span className={`tag ${INVOICE_STATUS[i.status][0]}`}>{INVOICE_STATUS[i.status][1]}</span>{!i.hasDetails && i.status === 1 && <div className="small muted">Add addresses and items</div>}</td>
                    <td className="mono small">{i.irn ? `${i.irn.slice(0, 12)}…` : '–'}</td>
                    <td>
                      <div className="row" style={{ gap: 10 }}>
                        {canEdit && i.status === 1 && <button className="link" onClick={() => void editInvoice(i)}>Edit</button>}
                        {canEdit && i.status === 1 && i.hasDetails && <button className="link" onClick={() => open({ kind: 'irn', invoice: i })}>Enter IRN</button>}
                        {canEdit && i.status === 1 && <button className="link" onClick={() => void attempt(async () => { await eInvoicingApi.discardInvoice(i.id); done(`Draft ${i.docNumber} discarded.`) })}>Discard</button>}
                        {i.irn && <button className="link" onClick={() => open({ kind: 'qr', invoice: i })}>IRN and QR</button>}
                        {canEdit && i.docType === 1 && i.status !== 3 && i.hasDetails && !bills.some(b => b.eInvoiceId === i.id && b.status !== 3) && (
                          <button className="link" onClick={() => void attempt(async () => open({ kind: 'ewb', initial: eWayBillFrom(i, await eInvoicingApi.getInvoiceDetails(i.id)) }))}>E-way bill</button>
                        )}
                        {canCancel && i.status === 2 && <button className="link" onClick={() => open({ kind: 'cancel', invoice: i })}>Record cancellation</button>}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )
        ) : (
          bills.length === 0 ? <p className="muted">No e-way bills yet. Choose a client and add the first one, or start from an e-invoice.</p> : (
            <table>
              <thead><tr>{pickAll}<th>Document</th><th>To</th><th style={num}>Total</th><th>Status</th><th>E-way bill</th><th>Vehicle</th><th>Actions</th></tr></thead>
              <tbody>
                {bills.map(b => (
                  <tr key={b.id}>
                    <td>{pick(b.id, b.docNumber)}</td>
                    <td><b>{b.docNumber}</b><br /><span className="small muted">{showDate(b.docDate)}{clientId ? '' : `, ${b.clientName}`}</span></td>
                    <td>{b.toTradeName}<br /><span className="small muted mono">{b.toGstin}</span></td>
                    <td style={num}>{inr.format(b.totalValue)}</td>
                    <td><span className={`tag ${EWB_STATUS[b.status][0]}`}>{EWB_STATUS[b.status][1]}</span>{!b.hasDetails && b.status === 5 && <div className="small muted">Add addresses and items</div>}</td>
                    <td>{b.ewbNumber ? <><span className="mono">{b.ewbNumber}</span><br /><span className="small muted">{b.validUntil ? `Valid until ${showTime(b.validUntil)}` : 'Validity starts when the vehicle is added'}</span></> : '–'}</td>
                    <td>{b.vehicleNumber ?? '–'}{b.distanceKm > 0 && <div className="small muted">{b.distanceKm} km</div>}</td>
                    <td>
                      <div className="row" style={{ gap: 10 }}>
                        {canEdit && b.status === 5 && <button className="link" onClick={() => void editBill(b)}>Edit</button>}
                        {canEdit && b.status === 5 && b.hasDetails && <button className="link" onClick={() => open({ kind: 'number', bill: b })}>Enter number</button>}
                        {canEdit && b.status === 5 && <button className="link" onClick={() => void attempt(async () => { await eInvoicingApi.discardEWayBill(b.id); done(`Draft for ${b.docNumber} discarded.`) })}>Discard</button>}
                        {canEdit && (b.status === 1 || b.status === 2 || b.status === 4) && <button className="link" onClick={() => open({ kind: 'vehicle', bill: b })}>Vehicle or validity</button>}
                        {canCancel && (b.status === 1 || b.status === 2) && <button className="link" onClick={() => open({ kind: 'cancelEwb', bill: b })}>Record cancellation</button>}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )
        )}
      </section>
    </>
  )
}
