-- 0081_llpin_in_company_master: an LLP is identified by its LLPIN (AAB-1234), not a 21-character CIN.
-- 0017 allowed only a CIN, so adding an LLP always failed. Other company classes still need a CIN; LLP rows
-- saved earlier with a CIN stay valid.
alter table company_master drop constraint if exists company_master_cin_check;
alter table company_master add constraint company_master_cin_check check (
  cin ~ '^[LU][0-9]{5}[A-Z]{2}[0-9]{4}[A-Z]{3}[0-9]{6}$'
  or (company_class = 'LLP' and cin ~ '^[A-Z]{3}-[0-9]{4}$')
);
