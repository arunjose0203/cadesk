-- 0090_hide_unused_einvoice_settings:
-- These settings were never read by anything: e-invoices go through the portal's own bulk upload, so there is no
-- environment to choose and no portal password to store. Anything a firm saved here is kept, only hidden.
update config_definitions set is_active = false where key in ('einv.enabled', 'einv.environment', 'einv.credentials_ref');
