-- 0079_compliance_modules: nil-TDS declarations (Form 121 / 15G / 15H), updated returns (ITR-U),
-- trust / NPO audit planning (Form 10B / 10BB / 112) and LLP turnover for Form 8 / Form 11.

create table if not exists nil_tds_declarations (
  id                      uuid primary key,
  firm_id                 uuid not null references firms(id) on delete cascade,
  client_id               uuid not null references clients(id) on delete cascade,
  payer_tan               text check (payer_tan is null or payer_tan ~ '^[A-Z]{4}[0-9]{5}[A-Z]$'),
  tax_year_start          int not null check (tax_year_start between 2015 and 2100),
  form                    text not null check (form in ('15G', '15H', '121')),
  sequence_no             int not null check (sequence_no > 0),
  uin                     text not null,
  declarant_name          text not null check (length(declarant_name) between 1 and 200),
  declarant_pan           text not null check (declarant_pan ~ '^[A-Z]{5}[0-9]{4}[A-Z]$'),
  declarant_status        text not null,
  date_of_birth           date,
  is_resident             boolean not null default true,
  estimated_total_income  numeric(18,2) not null default 0,
  estimated_tax           numeric(18,2) not null default 0,
  income_covered          numeric(18,2) not null default 0,
  income_nature           text check (income_nature is null or length(income_nature) <= 200),
  received_on             date not null,
  statement_due_date      date not null,
  reported_on             date,
  status                  text not null default 'received' check (status in ('received', 'reported')),
  warnings                text,
  created_at              timestamptz not null default now(),
  updated_at              timestamptz,
  unique (firm_id, client_id, tax_year_start, form, sequence_no)
);
create index if not exists ix_nil_tds_declarations_due on nil_tds_declarations (firm_id, status, statement_due_date);

create table if not exists updated_return_cases (
  id                         uuid primary key,
  firm_id                    uuid not null references firms(id) on delete cascade,
  client_id                  uuid not null references clients(id) on delete cascade,
  assessment_year_start      int not null check (assessment_year_start between 2015 and 2100),
  planned_filing_date        date not null,
  inputs_json                jsonb not null default '{}'::jsonb,
  band                       int not null default 0,
  additional_tax_rate        numeric(6,4) not null default 0,
  aggregate_tax_and_interest numeric(18,2) not null default 0,
  additional_income_tax      numeric(18,2) not null default 0,
  total_payable              numeric(18,2) not null default 0,
  status                     text not null default 'draft' check (status in ('draft', 'tax_paid', 'filed')),
  acknowledgement_no         text check (acknowledgement_no is null or length(acknowledgement_no) <= 60),
  filed_on                   date,
  created_at                 timestamptz not null default now(),
  updated_at                 timestamptz
);
create index if not exists ix_updated_return_cases_client on updated_return_cases (firm_id, client_id, assessment_year_start);

create table if not exists npo_audit_assessments (
  id                 uuid primary key,
  firm_id            uuid not null references firms(id) on delete cascade,
  client_id          uuid not null references clients(id) on delete cascade,
  tax_year_start     int not null check (tax_year_start between 2015 and 2100),
  inputs_json        jsonb not null default '{}'::jsonb,
  audit_required     boolean not null default true,
  form               text not null,
  size               text not null,
  due_date           date not null,
  status             text not null default 'draft' check (status in ('draft', 'tax_paid', 'filed')),
  acknowledgement_no text check (acknowledgement_no is null or length(acknowledgement_no) <= 60),
  filed_on           date,
  created_at         timestamptz not null default now(),
  updated_at         timestamptz
);
create index if not exists ix_npo_audit_assessments_client on npo_audit_assessments (firm_id, client_id, tax_year_start);

do $$
declare t text;
begin
  foreach t in array array['nil_tds_declarations', 'updated_return_cases', 'npo_audit_assessments'] loop
    execute format('alter table %I enable row level security', t);
    execute format('drop policy if exists %I on %I', t || '_firm_isolation', t);
    execute format('create policy %I on %I using (firm_id = app_current_firm()) with check (firm_id = app_current_firm())',
                   t || '_firm_isolation', t);
    execute format('grant select, insert, update, delete on %I to cadesk_app', t);
  end loop;
end
$$;

-- LLP: turnover decides small-LLP status, audit and the CS certificate on Form 11
alter table company_master add column if not exists annual_turnover numeric(18,2);
