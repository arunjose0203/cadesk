-- 0093_no_unproven_audit_claims:
-- New secretarial and cost audits used to start with every item already marked as complied with, with a ready-made
-- audit remark. An item nobody has saved since (updated_at is null) was never reviewed, so it goes back to
-- "NotReviewed". Certified audits are signed records and are left exactly as they are.

alter table secretarial_checklist_items alter column compliance_status set default 'NotReviewed';
alter table cost_record_heads alter column status set default 'NotReviewed';
alter table related_party_transactions alter column audit_committee_approval_status set default 'Pending';

update secretarial_checklist_items i set compliance_status = 'NotReviewed', auditor_remarks = ''
  from secretarial_audit_engagements e
 where e.id = i.engagement_id and e.audit_status <> 'Certified' and i.updated_at is null and i.compliance_status = 'Complied';

-- the counts and the stored MR-3 follow the items; the report is written again when next opened
update secretarial_audit_engagements e
   set complied_count = (select count(*) from secretarial_checklist_items i where i.engagement_id = e.id and i.compliance_status = 'Complied'),
       form_mr3_report_text = null
 where e.audit_status <> 'Certified';

update cost_record_heads h set status = 'NotReviewed', record_maintenance_system = ''
  from cost_audit_engagements e
 where e.id = h.engagement_id and e.audit_status not in ('Certified', 'FiledCRA4') and h.updated_at is null and h.status = 'Compliant';

update cost_audit_engagements set cost_audit_report_text = null where audit_status not in ('Certified', 'FiledCRA4');

-- A deal with no benchmark price was recorded as being at arm's length, and so as exempt from approval.
update related_party_transactions
   set is_arm_length = false, requires_shareholder_approval = exceeds_statutory_threshold
 where coalesce(benchmark_arm_length_price, 0) <= 0;

-- AQMM auto-scoring gave full marks with fixed claims that nobody had checked. Those marks go; the partner's own stay.
update aqmm_responses r set awarded_points = 0, partner_remarks = null, evidence_reference = null, is_auto_evaluated = false
  from aqmm_assessments a
 where a.id = r.assessment_id and a.status <> 'Certified' and r.is_auto_evaluated;

with s as (
  select assessment_id,
         least(coalesce(sum(awarded_points) filter (where section = 'PracticeManagement'), 0), 190) a,
         least(coalesce(sum(awarded_points) filter (where section = 'HumanResources'), 0), 110) b,
         least(coalesce(sum(awarded_points) filter (where section = 'AuditExecution'), 0), 300) c
    from aqmm_responses group by assessment_id)
update aqmm_assessments x
   set section_a_score = s.a, section_b_score = s.b, section_c_score = s.c, total_score = s.a + s.b + s.c,
       overall_percentage = round((s.a + s.b + s.c) * 100.0 / 600, 2),
       maturity_level = case when s.a + s.b + s.c >= 510 then 'Level 3' when s.a + s.b + s.c >= 450 then 'Level 2' else 'Level 1' end
  from s where s.assessment_id = x.id and x.status <> 'Certified';
