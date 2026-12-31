-- 0088_no_invented_identifiers:
-- Audit reports, notes to accounts and FEMA certificates printed sample registration, membership, CIN and UDIN values
-- when the real ones were missing. Firms now enter their registration number in Settings; a missing value prints blank.

insert into config_definitions (key, area, value_type, json_schema, default_value, lowest_scope, plan_value_is_cap, labels, sort_order) values
('general.firm_registration_number', 'general', 'string', '{"type":"string","pattern":"^([0-9]{6}[A-Z]?)?$"}', '""', 3, false, '{"en":"ICAI firm registration number, e.g. 004321S (printed on audit reports)"}', 90)
on conflict (key) do nothing;

update audit_independent_auditor_reports set firm_registration_number = '' where firm_registration_number = '100123W';
-- a UDIN carries the signing member's number in characters 3 to 8
update audit_independent_auditor_reports
   set partner_membership_number = case when udin ~ '^[0-9]{8}' then substr(udin, 3, 6) else '' end
 where partner_membership_number = '045678';

update audit_notes_to_accounts
   set note1_corporate_information = replace(replace(note1_corporate_information,
         'CIN: U74999MH2018PTC305123', 'CIN: [CIN not entered]'), 'PAN: AABCT1234F', 'PAN: [PAN not entered]')
 where note1_corporate_information like '%U74999MH2018PTC305123%' or note1_corporate_information like '%PAN: AABCT1234F%';

-- certificates drafted before anyone signed carried a sample signatory
update fema_firms_filings
   set generated_compliance_certificate = replace(replace(replace(replace(generated_compliance_certificate,
         'CA Rajesh Sharma', '________________'), 'Sharma &amp; Associates LLP', '________________'),
         '24214589BK99887766', '________________'), '</strong> 214589<br/>', '</strong> ________________<br/>')
 where certified_at is null and generated_compliance_certificate is not null;
