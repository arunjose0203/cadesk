-- 0092_no_invented_uae_references:
-- Approving a UAE corporate tax return used to make up a Federal Tax Authority reference and record the approver as
-- "Managing Partner". The reference is now typed in after filing. Until now nobody could type one, so every reference of
-- this shape is a made-up one. The stored export is dropped where it repeats them; it is written again when next exported.

update uae_corporate_tax_returns
   set submission_payload_json = null
 where fta_submission_reference ~ '^FTA-CT-[0-9]{4}-[0-9A-F]{8}$' or approved_by_name = 'Managing Partner';

update uae_corporate_tax_returns
   set fta_submission_reference = null
 where fta_submission_reference ~ '^FTA-CT-[0-9]{4}-[0-9A-F]{8}$';

update uae_corporate_tax_returns r set approved_by_name = u.name
  from users u where u.id = r.approved_by_user_id and u.firm_id = r.firm_id and r.approved_by_name = 'Managing Partner';

update uae_corporate_tax_returns r set prepared_by_name = u.name
  from users u where u.id = r.prepared_by_user_id and u.firm_id = r.firm_id and r.prepared_by_name = 'CA Staff';
