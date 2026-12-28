-- 0082_llp_filing_forms: allow the LLP annual forms (Form 11 annual return, Form 8 statement of account).
-- 0017 listed only company forms, so creating an LLP's yearly filings always failed.
alter table mca_annual_filings drop constraint if exists mca_annual_filings_form_type_check;
alter table mca_annual_filings add constraint mca_annual_filings_form_type_check check (form_type in (
  'AOC-4','AOC-4_XBRL','AOC-4_CFS','MGT-7','MGT-7A','ADT-1','DPT-3','MSME-1','DIR-12','MGT-14','CHG-1','LLP-11','LLP-8'));
