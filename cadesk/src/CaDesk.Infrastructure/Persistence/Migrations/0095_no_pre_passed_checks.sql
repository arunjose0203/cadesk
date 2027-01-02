-- 0095_no_pre_passed_checks:
-- Checks, documents held and audit conclusions started as "yes" (and places as Mumbai) before anyone looked.
-- New rows start as "no" / "not reviewed". Existing rows change only where no screen ever let a person choose the
-- value, and only while the work is not issued or finished. Everything else is left for the firm to look at.

-- 1. Column defaults
alter table audit_independent_auditor_reports
  alter column place_of_signature set default '',
  alter column clause143_3_a_information_obtained set default false,
  alter column clause143_3_b_proper_books_kept set default false,
  alter column clause143_3_c_agreement_with_books set default false,
  alter column clause143_3_d_compliance_with_as set default false,
  alter column clause143_3_h_internal_financial_controls_annexure set default false,
  alter column rule11_g_audit_trail_status set default 'NotReviewed',
  alter column has_caro2020_annexure set default false,
  add column if not exists statements_confirmed_at timestamptz,
  add column if not exists statements_confirmed_by uuid;
alter table client_kyc_records
  alter column sanctions_check_cleared set default false,
  alter column adverse_media_check_cleared set default false;
alter table director_din_records alter column dir3_kyc_status set default 'Pending';
alter table board_resolutions alter column passed_unanimously set default false;
alter table branch_audit_offices
  alter column branch_report_type set default 'Pending',
  alter column accounting_policies_consistent set default false,
  alter column related_party_transactions_disclosed set default false,
  alter column internal_controls_commensurate set default false;
alter table foreign_remittance_assessments
  alter column treaty_benefit_claimed set default false,
  alter column has_trc set default false,
  alter column has_form10f set default false,
  alter column no_pe_declaration set default false,
  alter column beneficial_ownership_confirmed set default false,
  alter column mli_ppt_passed set default false;
alter table related_party_transactions alter column is_ordinary_course_of_business set default false;
alter table board_meeting_audit_records alter column secretarial_standard_complied set default false;
alter table cost_audit_engagements alter column audit_committee_recommended set default false;
alter table uae_tax_profiles alter column audited_financials_available set default false;
alter table paper_book_documents alter column is_certified set default false;
alter table brsr_core_reports alter column operates_zero_liquid_discharge set default false;
alter table cirp_cases
  alter column nclt_bench set default '',
  alter column moratorium_section_14_declared set default false;

-- 2. Draft audit reports: the section 143(3) and Rule 11 statements were filled in by CaDesk, never by the auditor
update audit_independent_auditor_reports
   set clause143_3_a_information_obtained = false, clause143_3_b_proper_books_kept = false, clause143_3_c_agreement_with_books = false,
       clause143_3_d_compliance_with_as = false, clause143_3_h_internal_financial_controls_annexure = false, has_caro2020_annexure = false,
       rule11_a_pending_litigations = '', rule11_b_foreseeable_losses = '', rule11_c_iepf_transfers = '',
       rule11_e_intermediary_funds = '', rule11_f_dividend_compliance = ''
 where status <> 'IssuedWithUdin';
update audit_independent_auditor_reports set rule11_g_audit_trail_status = 'NotReviewed', rule11_g_audit_trail_remarks = ''
 where status <> 'IssuedWithUdin' and rule11_g_audit_trail_remarks like 'Based on our examination, the Company has used accounting software for maintaining%';

-- 3. Internal audit template controls came with invented walkthroughs, samples and results
update rcm_control_items c
   set walkthrough_performed = false, walkthrough_date = null, design_effectiveness = 'NotTested', sample_size = 0,
       operating_effectiveness = 'NotTested', residual_risk_rating = c.inherent_risk_rating
  from internal_audit_engagements e
 where e.id = c.engagement_id and e.status <> 'Completed' and c.updated_at is null and c.tested_at is null and c.tested_by = ''
   and c.walkthrough_performed and c.walkthrough_reference = '' and c.control_code like '%-CTL-01';
update internal_audit_engagements e
   set health_score_percentage = coalesce((
         select round(100.0 * count(*) filter (where c.operating_effectiveness in ('Effective', 'OperatingEffectively') and c.exceptions_count = 0) / nullif(count(*), 0), 2)
           from rcm_control_items c where c.engagement_id = e.id and c.operating_effectiveness <> 'NotTested'), 0)
 where e.status <> 'Completed';

-- 4. Branches that have not sent returns: no report yet, no confirmations yet
update branch_audit_offices
   set accounting_policies_consistent = false, related_party_transactions_disclosed = false, internal_controls_commensurate = false,
       branch_report_type = case when branch_report_type = 'Clean' and coalesce(branch_audit_report_ref, '') = '' then 'Pending' else branch_report_type end
 where status in ('Assigned', 'PackageSent') and last_submitted_at is null;

-- 5. Remittance documents that CaDesk marked as verified by itself go back to pending, so Form 15CB waits for a person
update foreign_remittance_checklists i set status = 'Pending', verification_notes = '', verified_at = null
  from foreign_remittance_assessments a
 where a.id = i.assessment_id and a.status not in ('Certified', 'Filed') and i.updated_at is null and i.status = 'Verified';
