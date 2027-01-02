-- 0094_no_assumed_ecb_answer:
-- Every new secretarial audit said "Company has not availed any ECB" although nobody had looked. Untouched rows
-- in audits that are not certified go back to "NotReviewed" (see 0093).

update secretarial_checklist_items i set compliance_status = 'NotReviewed', auditor_remarks = ''
  from secretarial_audit_engagements e
 where e.id = i.engagement_id and e.audit_status <> 'Certified' and i.updated_at is null
   and i.clause_code = 'FEMA-ECB' and i.compliance_status = 'NotApplicable';

update secretarial_audit_engagements e
   set not_applicable_count = (select count(*) from secretarial_checklist_items i where i.engagement_id = e.id and i.compliance_status = 'NotApplicable')
 where e.audit_status <> 'Certified';
