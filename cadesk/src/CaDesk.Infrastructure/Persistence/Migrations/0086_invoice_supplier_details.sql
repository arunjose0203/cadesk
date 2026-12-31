-- 0086_invoice_supplier_details:
-- Client invoices printed a sample GSTIN, address, bank account and UPI id for every firm, because there was nowhere
-- to enter the real ones. Firms now enter them in Settings; what is not entered is left off the invoice.

insert into config_definitions (key, area, value_type, json_schema, default_value, lowest_scope, plan_value_is_cap, labels, sort_order) values
('billing.supplier_gstin',   'billing', 'string', '{"type":"string","pattern":"^([0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z])?$"}', '""', 3, false, '{"en":"Your firm''s GSTIN (printed on invoices)"}', 1),
('billing.supplier_address', 'billing', 'string', '{"type":"string","maxLength":300}', '""', 3, false, '{"en":"Your firm''s address (printed on invoices)"}', 2),
('billing.bank_details',     'billing', 'string', '{"type":"string","maxLength":300}', '""', 3, false, '{"en":"Bank account for payments: bank, account number, IFSC (printed on invoices)"}', 3),
('billing.upi_id',           'billing', 'string', '{"type":"string","maxLength":100,"pattern":"^([A-Za-z0-9._-]{2,}@[A-Za-z0-9.-]{2,})?$"}', '""', 3, false, '{"en":"UPI ID for payments (printed on invoices)"}', 4)
on conflict (key) do nothing;

-- Take the sample values off existing invoices. Amounts are not touched.
update invoices set supplier_gstin = '', supplier_state = '', supplier_state_code = '' where supplier_gstin = '32AAACB1234F1Z5';
update invoices set supplier_address = '' where supplier_address = 'Chartered Accountants Bhavan, MG Road, Ernakulam, Kerala - 682016';
update invoices set recipient_address = '' where recipient_address = 'Client Registered Office Address';
