import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { connectedBankingApi, friendlyErrorMessage, type BankAccountDto, type CreatePayoutItemInput, type PayoutBatch } from './api'
import { inr, num, showTime } from './einvoicing/drafts'
import { Field, Row } from './einvoicing/fields'
import { download } from './gst/vault'

/* Payment batches: one person prepares, another approves, the bank pays from the uploaded file, and the
   bank's UTRs close the batch. CaDesk is not connected to any bank and never moves money itself. */

const STATUS: Record<string, [tag: string, label: string]> = {
  Draft: ['muted', 'Draft'],
  PendingApproval: ['pending', 'Waiting for approval'],
  Authorized: ['info', 'Approved, bank file not made'],
  Processing: ['info', 'With the bank'],
  Completed: ['done', 'Bank result recorded'],
  Rejected: ['overdue', 'Rejected'],
  Failed: ['overdue', 'Failed at the bank'],
}
const ITEM_TAG: Record<string, string> = { Paid: 'done', Failed: 'overdue', Authorized: 'info' }
const TYPES = [['VendorInvoice', 'Vendor invoice'], ['StaffSalary', 'Salary'], ['Reimbursement', 'Reimbursement']]
const TAXES = [['GstChallan', 'GST'], ['TdsChallan', 'TDS or TCS'], ['AdvanceTaxChallan', 'Income tax']]
const blankItem = (): CreatePayoutItemInput => ({ payoutType: 'VendorInvoice', beneficiaryName: '', beneficiaryAccountNumber: '', beneficiaryIfsc: '', amount: 0, paymentMode: 'NEFT', narration: '' })

type Form = 'vendors' | 'challan' | null
type Action = { batch: PayoutBatch; kind: 'approve' | 'reject' | 'results' } | null

function useSubmit(work: () => Promise<void>) {
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true); setError(null)
    try { await work() } catch (err) { setError(friendlyErrorMessage(err)) } finally { setBusy(false) }
  }
  return { submit, error, busy }
}

function Buttons({ busy, error, label, onClose }: { busy: boolean; error: string | null; label: string; onClose: () => void }) {
  return (
    <>
      {error && <p className="notice small" role="alert">{error}</p>}
      <div className="row">
        <button type="submit" disabled={busy}>{busy ? 'Saving…' : label}</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </>
  )
}

function AccountSelect({ accounts, value, onChange }: { accounts: BankAccountDto[]; value: string; onChange: (id: string) => void }) {
  return (
    <Field label="Pay from" width={300}>
      <select required value={value} onChange={e => onChange(e.target.value)}>
        <option value="">Choose…</option>
        {accounts.filter(a => a.isActive).map(a => <option key={a.id} value={a.id}>{a.clientName}: {a.bankName} {a.accountNumber}</option>)}
      </select>
    </Field>
  )
}

function BalanceNote({ account, amount }: { account?: BankAccountDto; amount: number }) {
  if (!account || amount <= 0) return null
  return (
    <p className={amount > account.currentBalance ? 'notice small' : 'small muted'}>
      Total {inr.format(amount)}. The last balance CaDesk has for this account is {inr.format(account.currentBalance)}
      {amount > account.currentBalance ? ', less than this batch. Check the balance with the bank.' : '; it comes from imported statements, not live from the bank.'}
    </p>
  )
}

function VendorForm({ accounts, onDone, onClose }: { accounts: BankAccountDto[]; onDone: (m: string) => void; onClose: () => void }) {
  const [account, setAccount] = useState('')
  const [title, setTitle] = useState('')
  const [remarks, setRemarks] = useState('')
  const [date, setDate] = useState('')
  const [items, setItems] = useState([blankItem()])
  const set = (i: number, patch: Partial<CreatePayoutItemInput>) => setItems(items.map((x, n) => (n === i ? { ...x, ...patch } : x)))
  const { submit, error, busy } = useSubmit(async () => {
    const b = await connectedBankingApi.createPayoutBatch({
      bankAccountId: account, title, makerRemarks: remarks || undefined, scheduledExecutionDate: date || undefined,
      items: items.map(i => ({ ...i, narration: i.narration || title })),
    })
    onDone(`${b.batchNumber} saved. Send it for approval when it is ready.`)
  })
  return (
    <form className="card" onSubmit={submit} aria-label="New payment batch">
      <h3>New payment batch</h3>
      <Row>
        <AccountSelect accounts={accounts} value={account} onChange={setAccount} />
        <Field label="Title" width={220}><input required value={title} maxLength={150} onChange={e => setTitle(e.target.value)} /></Field>
        <Field label="Pay on (optional)"><input type="date" value={date} onChange={e => setDate(e.target.value)} /></Field>
        <Field label="Note for the approver (optional)" width={220}><input value={remarks} maxLength={500} onChange={e => setRemarks(e.target.value)} /></Field>
      </Row>
      <div style={{ position: 'relative', overflowX: 'auto' }}>
        <table>
          <thead><tr><th>Type</th><th>Beneficiary</th><th>Account number</th><th>IFSC</th><th style={num}>Amount</th><th>Mode</th><th>Narration</th><th>Invoice no.</th><th><span className="sr-only">Remove</span></th></tr></thead>
          <tbody>
            {items.map((x, i) => (
              <tr key={i}>
                <td><select aria-label={`Type, payment ${i + 1}`} value={x.payoutType} onChange={e => set(i, { payoutType: e.target.value })}>{TYPES.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></td>
                <td><input required aria-label={`Beneficiary, payment ${i + 1}`} value={x.beneficiaryName} onChange={e => set(i, { beneficiaryName: e.target.value })} style={{ minWidth: 150 }} /></td>
                <td><input required aria-label={`Account number, payment ${i + 1}`} value={x.beneficiaryAccountNumber} onChange={e => set(i, { beneficiaryAccountNumber: e.target.value.trim() })} style={{ minWidth: 140 }} /></td>
                <td><input required aria-label={`IFSC, payment ${i + 1}`} maxLength={11} value={x.beneficiaryIfsc} onChange={e => set(i, { beneficiaryIfsc: e.target.value.trim().toUpperCase() })} style={{ width: 120 }} /></td>
                <td><input required type="number" min="0.01" step="0.01" aria-label={`Amount, payment ${i + 1}`} value={x.amount || ''} onChange={e => set(i, { amount: Number(e.target.value) || 0 })} style={{ width: 120, textAlign: 'right' }} /></td>
                <td><select aria-label={`Mode, payment ${i + 1}`} value={x.paymentMode} onChange={e => set(i, { paymentMode: e.target.value })}>{['NEFT', 'RTGS', 'IMPS'].map(m => <option key={m}>{m}</option>)}</select></td>
                <td><input aria-label={`Narration, payment ${i + 1}`} maxLength={30} value={x.narration} onChange={e => set(i, { narration: e.target.value })} style={{ minWidth: 120 }} /></td>
                <td><input aria-label={`Invoice number, payment ${i + 1}`} maxLength={30} value={x.invoiceOrChallanRef ?? ''} onChange={e => set(i, { invoiceOrChallanRef: e.target.value || undefined })} style={{ width: 110 }} /></td>
                <td>{items.length > 1 && <button type="button" className="link" aria-label={`Remove payment ${i + 1}`} onClick={() => setItems(items.filter((_, n) => n !== i))}>Remove</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p><button type="button" className="ghost" onClick={() => setItems([...items, blankItem()])}>Add a payment</button></p>
      <BalanceNote account={accounts.find(a => a.id === account)} amount={items.reduce((n, i) => n + i.amount, 0)} />
      <Buttons busy={busy} error={error} label="Save draft" onClose={onClose} />
    </form>
  )
}

function ChallanForm({ accounts, onDone, onClose }: { accounts: BankAccountDto[]; onDone: (m: string) => void; onClose: () => void }) {
  const [f, setF] = useState({ bankAccountId: '', payoutType: 'GstChallan', taxpayerId: '', challanReference: '', beneficiaryName: '', beneficiaryAccountNumber: '', beneficiaryIfsc: '', amount: 0, paymentMode: 'NEFT', validTill: '' })
  const text = (key: 'taxpayerId' | 'challanReference' | 'beneficiaryName' | 'beneficiaryAccountNumber' | 'beneficiaryIfsc', label: string, width?: number) => (
    <Field label={label} width={width}><input required value={f[key]} onChange={e => setF({ ...f, [key]: e.target.value.toUpperCase() })} /></Field>
  )
  const { submit, error, busy } = useSubmit(async () => {
    const b = await connectedBankingApi.createTaxChallan(f)
    onDone(`${b.batchNumber} saved. Send it for approval when it is ready.`)
  })
  return (
    <form className="card" onSubmit={submit} aria-label="Tax challan payment">
      <h3>Pay a tax challan by NEFT or RTGS</h3>
      <p className="small muted">Create the challan on the tax portal first and choose NEFT/RTGS there. Copy everything below from the mandate form it gives: the account is different for each challan.</p>
      <Row>
        <AccountSelect accounts={accounts} value={f.bankAccountId} onChange={bankAccountId => setF({ ...f, bankAccountId })} />
        <Field label="Tax"><select value={f.payoutType} onChange={e => setF({ ...f, payoutType: e.target.value })}>{TAXES.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Field>
        {text('taxpayerId', 'PAN, TAN or GSTIN', 180)}
        {text('challanReference', 'CPIN or CRN', 180)}
      </Row>
      <Row>
        {text('beneficiaryName', 'Beneficiary name', 180)}
        {text('beneficiaryAccountNumber', 'Beneficiary account number', 180)}
        {text('beneficiaryIfsc', 'Beneficiary IFSC')}
        <Field label="Amount"><input required type="number" min="1" step="0.01" value={f.amount || ''} onChange={e => setF({ ...f, amount: Number(e.target.value) || 0 })} /></Field>
        <Field label="Mode"><select value={f.paymentMode} onChange={e => setF({ ...f, paymentMode: e.target.value })}><option>NEFT</option><option>RTGS</option></select></Field>
        <Field label="Challan valid till"><input required type="date" value={f.validTill} onChange={e => setF({ ...f, validTill: e.target.value })} /></Field>
      </Row>
      <BalanceNote account={accounts.find(a => a.id === f.bankAccountId)} amount={f.amount} />
      <Buttons busy={busy} error={error} label="Save draft" onClose={onClose} />
    </form>
  )
}

function ApproveForm({ batch, onDone, onClose }: { batch: PayoutBatch; onDone: (m: string) => void; onClose: () => void }) {
  const [password, setPassword] = useState('')
  const [code, setCode] = useState('')
  const { submit, error, busy } = useSubmit(async () => {
    await connectedBankingApi.authorizePayoutBatch(batch.id, { password, code: code || undefined })
    onDone(`${batch.batchNumber} approved. Make the bank file and upload it to the bank.`)
  })
  return (
    <form className="card" onSubmit={submit} aria-label={`Approve ${batch.batchNumber}`}>
      <h3>Approve {batch.batchNumber}: {inr.format(batch.totalAmount)} to {batch.totalCount} beneficiar{batch.totalCount === 1 ? 'y' : 'ies'}</h3>
      <p className="small muted">Prepared by {batch.makerName}. Check the accounts and amounts, then confirm it is you. The bank pays only after the file is uploaded and approved there.</p>
      <Items batch={batch} />
      <Row>
        <Field label="Your CaDesk password"><input required type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} /></Field>
        <Field label="Authenticator code, if two-step sign-in is on"><input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={e => setCode(e.target.value)} /></Field>
      </Row>
      <Buttons busy={busy} error={error} label="Approve" onClose={onClose} />
    </form>
  )
}

function RejectForm({ batch, onDone, onClose }: { batch: PayoutBatch; onDone: (m: string) => void; onClose: () => void }) {
  const [reason, setReason] = useState('')
  const { submit, error, busy } = useSubmit(async () => {
    await connectedBankingApi.rejectPayoutBatch(batch.id, { reason })
    onDone(`${batch.batchNumber} rejected.`)
  })
  return (
    <form className="card" onSubmit={submit} aria-label={`Reject ${batch.batchNumber}`}>
      <h3>Reject {batch.batchNumber}</h3>
      <Row><Field label="What needs correcting" width={400}><input required value={reason} onChange={e => setReason(e.target.value)} /></Field></Row>
      <Buttons busy={busy} error={error} label="Reject" onClose={onClose} />
    </form>
  )
}

function ResultsForm({ batch, onDone, onClose }: { batch: PayoutBatch; onDone: (m: string) => void; onClose: () => void }) {
  const open = batch.items.filter(i => i.status !== 'Paid')
  const [r, setR] = useState<Record<string, { result: '' | 'paid' | 'failed'; text: string }>>({})
  const { submit, error, busy } = useSubmit(async () => {
    const results = open.filter(i => r[i.id]?.result).map(i => {
      const { result, text } = r[i.id]
      return result === 'paid' ? { itemId: i.id, paid: true, utrNumber: text } : { itemId: i.id, paid: false, failureReason: text }
    })
    await connectedBankingApi.recordResults(batch.id, results)
    onDone(`Bank result recorded for ${results.length} payment${results.length === 1 ? '' : 's'} in ${batch.batchNumber}.`)
  })
  return (
    <form className="card" onSubmit={submit} aria-label={`Bank result for ${batch.batchNumber}`}>
      <h3>Bank result for {batch.batchNumber}</h3>
      <p className="small muted">Copy the UTR of each payment from the bank's report. You can record some now and the rest later.</p>
      <table>
        <thead><tr><th>Beneficiary</th><th style={num}>Amount</th><th>Result</th><th>UTR, or why it failed</th></tr></thead>
        <tbody>
          {open.map(i => {
            const v = r[i.id] ?? { result: '', text: '' }
            return (
              <tr key={i.id}>
                <td>{i.beneficiaryName}</td>
                <td style={num}>{inr.format(i.amount)}</td>
                <td><select aria-label={`Result for ${i.beneficiaryName}`} value={v.result} onChange={e => setR({ ...r, [i.id]: { ...v, result: e.target.value as typeof v.result } })}><option value="">Not yet</option><option value="paid">Paid</option><option value="failed">Failed</option></select></td>
                <td><input aria-label={`UTR or reason for ${i.beneficiaryName}`} disabled={!v.result} required={!!v.result} value={v.text} onChange={e => setR({ ...r, [i.id]: { ...v, text: e.target.value } })} /></td>
              </tr>
            )
          })}
        </tbody>
      </table>
      <Buttons busy={busy} error={error} label="Record result" onClose={onClose} />
    </form>
  )
}

function Items({ batch }: { batch: PayoutBatch }) {
  return (
    <div style={{ position: 'relative', overflowX: 'auto', marginBottom: 10 }}>
      <table>
        <thead><tr><th>Beneficiary</th><th>Account</th><th>Mode</th><th>Reference</th><th style={num}>Amount</th><th>Status</th></tr></thead>
        <tbody>
          {batch.items.map(i => (
            <tr key={i.id}>
              <td>{i.beneficiaryName}<div className="small muted">{i.narration}</div></td>
              <td className="mono small">{i.beneficiaryAccountNumber}<br />{i.beneficiaryIfsc}</td>
              <td>{i.paymentMode}</td>
              <td>{i.invoiceOrChallanRef ?? '–'}</td>
              <td style={num}>{inr.format(i.amount)}</td>
              <td><span className={`tag ${ITEM_TAG[i.status] ?? 'muted'}`}>{i.status === 'Authorized' ? 'Approved' : i.status}</span>{(i.utrNumber || i.failureReason) && <div className="small mono">{i.utrNumber ?? i.failureReason}</div>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

export default function ConnectedBankingDesk({ accounts, can, onImportStatement }: {
  accounts: BankAccountDto[]
  can?: (p: string) => boolean
  onImportStatement: () => void
}) {
  const canPrepare = can?.('banking.payout.create') ?? true
  const canApprove = can?.('banking.payout.approve') ?? true
  const [batches, setBatches] = useState<PayoutBatch[] | null>(null)
  const [form, setForm] = useState<Form>(null)
  const [action, setAction] = useState<Action>(null)
  const [shown, setShown] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const load = useCallback(() => connectedBankingApi.getPayouts().then(setBatches).catch(e => setError(friendlyErrorMessage(e, 'The batches could not be loaded.'))), [])
  useEffect(() => { void load() }, [load])

  const close = () => { setForm(null); setAction(null) }
  const done = (m: string) => { close(); setError(null); setMessage(m); void load() }
  const attempt = async (work: () => Promise<string>) => {
    setError(null); setMessage(null)
    try { done(await work()) } catch (e) { setError(friendlyErrorMessage(e)) }
  }
  const start = (f: Form, a: Action) => { setMessage(null); setError(null); setForm(f); setAction(a) }
  const bankFile = (b: PayoutBatch) => attempt(async () => {
    const f = await connectedBankingApi.bankFile(b.id)
    download(f.fileName, f.content, 'text/csv')
    return `${f.fileName} has ${f.count} payment${f.count === 1 ? '' : 's'}. Upload it once in the bank's bulk payment screen, then record the UTRs here.`
  })

  return (
    <>
      <section className="card">
        <h2>Payments</h2>
        <p className="muted" style={{ maxWidth: 780 }}>
          1. Prepare a batch. 2. Someone else approves it. 3. Make the bank file and upload it in the bank's bulk payment screen. 4. Record the UTRs the bank gives.
          CaDesk is not connected to your bank and does not move money. The file is a plain CSV; most banks let you map its columns once.
        </p>
        {canPrepare && (
          <div className="row">
            <button disabled={accounts.length === 0} onClick={() => start('vendors', null)}>New payment batch</button>
            <button className="ghost" disabled={accounts.length === 0} onClick={() => start('challan', null)}>Pay a tax challan</button>
          </div>
        )}
        {accounts.length === 0 && <p className="small muted">Add the client's bank account first, under Bank Accounts.</p>}
        <p className="small muted" style={{ marginBottom: 0 }}>
          Bank transactions come in from statement files. <button className="link" onClick={onImportStatement}>Import a statement</button> Live bank feeds need an agreement with a licensed Account Aggregator, so CaDesk does not offer them yet.
        </p>
        {message && <p className="small" role="status">{message}</p>}
        {error && <p className="notice small" role="alert">{error}</p>}
      </section>

      {form === 'vendors' && <VendorForm accounts={accounts} onDone={done} onClose={close} />}
      {form === 'challan' && <ChallanForm accounts={accounts} onDone={done} onClose={close} />}
      {action?.kind === 'approve' && <ApproveForm key={action.batch.id} batch={action.batch} onDone={done} onClose={close} />}
      {action?.kind === 'reject' && <RejectForm key={action.batch.id} batch={action.batch} onDone={done} onClose={close} />}
      {action?.kind === 'results' && <ResultsForm key={action.batch.id} batch={action.batch} onDone={done} onClose={close} />}

      <section className="card" style={{ position: 'relative', overflowX: 'auto' }}>
        {batches === null ? <p className="muted">Loading…</p> : batches.length === 0 ? <p className="muted">No payment batches yet.</p> : (
          <table>
            <thead><tr><th>Batch</th><th>Pay from</th><th style={num}>Total</th><th>Status</th><th>Prepared, approved</th><th>Actions</th></tr></thead>
            <tbody>
              {batches.map(b => {
                const [tag, label] = STATUS[b.status] ?? ['muted', b.status]
                return (
                  <tr key={b.id}>
                    <td>
                      <b>{b.batchNumber}</b><br /><span className="small muted">{b.title}</span>
                      {shown === b.id && <Items batch={b} />}
                    </td>
                    <td>{b.clientName}<br /><span className="small muted">{b.bankName} {b.accountNumber}</span></td>
                    <td style={num}>{inr.format(b.totalAmount)}<br /><span className="small muted">{b.totalCount} payment{b.totalCount === 1 ? '' : 's'}</span></td>
                    <td><span className={`tag ${tag}`}>{label}</span>{b.rejectionReason && <div className="small muted">{b.rejectionReason}</div>}</td>
                    <td className="small">{b.makerName}{b.checkerName && b.authorizedAt && <><br />{b.checkerName}, {showTime(b.authorizedAt)}</>}</td>
                    <td>
                      <div className="row" style={{ gap: 10 }}>
                        <button className="link" aria-expanded={shown === b.id} onClick={() => setShown(shown === b.id ? null : b.id)}>{shown === b.id ? 'Hide' : 'Details'}</button>
                        {canPrepare && b.status === 'Draft' && <button className="link" onClick={() => void attempt(async () => { await connectedBankingApi.submitPayoutBatch(b.id); return `${b.batchNumber} sent for approval.` })}>Send for approval</button>}
                        {canApprove && b.status === 'PendingApproval' && <button className="link" onClick={() => start(null, { batch: b, kind: 'approve' })}>Approve</button>}
                        {canApprove && b.status === 'PendingApproval' && <button className="link" onClick={() => start(null, { batch: b, kind: 'reject' })}>Reject</button>}
                        {canPrepare && b.status === 'Authorized' && <button className="link" onClick={() => void bankFile(b)}>Make bank file</button>}
                        {canPrepare && b.status === 'Processing' && <button className="link" onClick={() => start(null, { batch: b, kind: 'results' })}>Record UTRs</button>}
                        {canPrepare && b.status === 'Processing' && <button className="link" title="The same file. Do not upload it twice." onClick={() => void bankFile(b)}>Bank file again</button>}
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        )}
      </section>
    </>
  )
}
