-- 0075_hash_ledger_agent_tokens (Sprint 76.3): sync-agent tokens are stored as a SHA-256 hex hash, never in plain text.
-- The API hashes the token an agent presents (X-CaDesk-Agent-Token header) and looks up the hash, so agents that
-- were already set up keep working. ledger_sync_find_agent_by_token() and its RLS policy now receive the hash.
update erp_sync_agent_configs
   set agent_token = encode(sha256(convert_to(agent_token, 'UTF8')), 'hex')
 where agent_token like 'ca\_sync\_%';
