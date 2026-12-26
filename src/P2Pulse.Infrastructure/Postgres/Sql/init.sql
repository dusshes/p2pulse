CREATE TABLE IF NOT EXISTS active_orders (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    exchange varchar(64) NOT NULL,
    external_order_id varchar(128) NOT NULL,
    token_id varchar(32) NOT NULL,
    currency_id varchar(16) NOT NULL,
    side varchar(1) NOT NULL CHECK (side IN ('0', '1')),
    merchant_id varchar(128) NOT NULL DEFAULT '',
    merchant_name varchar(255) NOT NULL,
    price numeric(18, 8) NOT NULL,
    available_amount numeric(18, 8) NOT NULL,
    min_limit numeric(18, 2) NOT NULL,
    max_limit numeric(18, 2) NOT NULL,
    payment_methods jsonb NOT NULL DEFAULT '[]'::jsonb,
    orders_count integer NOT NULL DEFAULT 0,
    completion_rate numeric(5, 2) NOT NULL DEFAULT 0,
    is_verified BOOLEAN NOT NULL DEFAULT FALSE,
    is_online BOOLEAN NOT NULL DEFAULT FALSE,
    avg_release_time_minutes NUMERIC(10, 2) NULL,
    is_active boolean NOT NULL DEFAULT true,
    first_seen_at timestamptz NOT NULL DEFAULT NOW(),
    last_seen_at timestamptz NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_exchange_order
    ON active_orders (exchange, external_order_id);

ALTER TABLE active_orders ADD COLUMN IF NOT EXISTS is_verified BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE active_orders ADD COLUMN IF NOT EXISTS is_online BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE active_orders ADD COLUMN IF NOT EXISTS avg_release_time_minutes NUMERIC(10, 2) NULL;

CREATE INDEX IF NOT EXISTS ix_active_orders_book_active
    ON active_orders (exchange, token_id, currency_id, side)
    WHERE is_active;

CREATE TABLE IF NOT EXISTS payment_method_mappings (
    id SERIAL PRIMARY KEY,
    exchange VARCHAR(32) NOT NULL,
    raw_code VARCHAR(128) NOT NULL,
    raw_name VARCHAR(256) NULL,
    canonical_code VARCHAR(64) NOT NULL,
    is_mapped BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_payment_mapping_exchange_code
    ON payment_method_mappings (exchange, raw_code);

CREATE INDEX IF NOT EXISTS ix_payment_mapping_unmapped
    ON payment_method_mappings (is_mapped)
    WHERE is_mapped = FALSE;

CREATE TABLE IF NOT EXISTS system_state (
    key VARCHAR(64) PRIMARY KEY,
    value TEXT NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
