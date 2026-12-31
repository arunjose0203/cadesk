-- 0089_real_einvoice_and_payouts:
-- E-invoicing invented acknowledgement numbers, signed QR codes and e-way bill numbers; approving a payout marked it
-- paid and reduced the account balance although no bank was involved. Both now work from files the portals and banks
-- accept, and record only what those return. This clears the invented values.

alter table einvoice_records add column if not exists payload jsonb;
alter table eway_bill_records add column if not exists payload jsonb;
alter table eway_bill_records alter column ewb_number drop not null;
alter table eway_bill_records alter column ewb_date drop not null;
alter table eway_bill_records alter column ewb_date drop default;
alter table eway_bill_records alter column valid_until drop not null;
alter table eway_bill_records alter column status set default 'Draft';

-- Every e-invoice and e-way bill made so far carries invented numbers: there was no way to enter real ones.
-- They go back to drafts. Their addresses and items were never asked for, so they must be completed before upload.
update einvoice_records
   set irn = null, ack_no = null, ack_date = null, signed_qr_code = null, status = 'Draft',
       cancel_reason = null, cancel_remarks = null, cancelled_at = null
 where payload is null;
update eway_bill_records
   set ewb_number = null, ewb_date = null, valid_until = null, status = 'Draft', cancel_reason = null, cancelled_at = null
 where payload is null;

-- Balances reduced by an approval that paid nothing, unless a later statement has already set the true balance.
update bank_accounts a
   set current_balance = a.current_balance + b.total
  from (select p.bank_account_id, sum(p.total_amount) as total
          from payout_batches p
         where p.status = 'Completed'
           and not exists (select 1 from payout_items i where i.batch_id = p.id and i.utr_number is not null)
           and not exists (select 1 from bank_statements s
                            where s.bank_account_id = p.bank_account_id and s.format <> 'OPEN_BANKING_API' and s.created_at > p.executed_at)
         group by p.bank_account_id) b
 where b.bank_account_id = a.id;

-- Tax challans prepared against made-up government accounts must never be paid.
update payout_batches p
   set status = 'Rejected', executed_at = null, updated_at = now(),
       rejection_reason = 'The account details were placeholders. Create the challan on the tax portal and prepare the payment from its mandate form.'
 where exists (select 1 from payout_items i
                where i.batch_id = p.id and i.utr_number is null and i.beneficiary_ifsc in ('RBIS0CBDT01', 'RBIS0GST001')
                  and i.beneficiary_account_number in ('10452391001', '10452391002', '10452391003'));

-- Other approved batches: approved, not yet paid.
update payout_batches p
   set status = 'Authorized', executed_at = null, auth_reference = null, updated_at = now()
 where p.status = 'Completed'
   and not exists (select 1 from payout_items i where i.batch_id = p.id and i.utr_number is not null);

-- "Live sync" stored empty statements.
delete from bank_statements s
 where s.format = 'OPEN_BANKING_API' and s.total_transactions = 0
   and not exists (select 1 from bank_transactions t where t.statement_id = s.id);
update connected_bank_credentials set status = 'Disconnected' where status = 'Connected';

update permissions set description = 'View e-invoices, IRN details, QR codes and e-way bills' where code = 'einvoice.read';
update permissions set description = 'Prepare e-invoice and e-way bill files and record the numbers the portals return' where code = 'einvoice.generate';
update permissions set description = 'Record e-invoice and e-way bill cancellations made on the portal' where code = 'einvoice.cancel';
update permissions set description = 'Prepare payment batches, make bank files and record UTRs' where code in ('banking.payout.create', 'banking.payout.maker');
update permissions set description = 'Approve or reject payment batches prepared by someone else' where code in ('banking.payout.approve', 'banking.payout.checker');
