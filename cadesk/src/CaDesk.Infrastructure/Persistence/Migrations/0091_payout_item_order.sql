-- 0091_payout_item_order:
-- Preserves submission order for payout items so bulk bank CSV exports and batch views match the maker's entry order.
ALTER TABLE payout_items ADD COLUMN IF NOT EXISTS line_order INT NOT NULL DEFAULT 0;
