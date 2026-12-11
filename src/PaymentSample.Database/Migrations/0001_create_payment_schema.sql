-- Payment module schema.

CREATE SCHEMA payment;

-- An amount exact to the second decimal place, as PaymentAmountRules in Core. numeric without a fixed scale lets the CHECK
-- see the exact value before any rounding, so a digit beyond the second decimal place is rejected, not rounded.
-- The upper limit is the range of numeric(18, 2): 16 digits before the decimal point and 2 after it.
CREATE DOMAIN payment.amount AS numeric
    CONSTRAINT ck_amount_positive_value
        CHECK (VALUE > 0 AND VALUE <= 9999999999999999.99 AND VALUE = trunc(VALUE, 2));

-- Dictionaries are stored as smallint codes. The names live in Core, in the Code of each DictionaryValue; every
-- domain allows exactly the codes of the supported values, so a code unknown to the application cannot be stored.

-- Currency: the ISO 4217 numeric code. 985 = PLN.
CREATE DOMAIN payment.currency AS smallint
    CONSTRAINT ck_currency_supported CHECK (VALUE IN (985));

-- PaymentProvider: 1 = PayU, 2 = Przelewy24.
CREATE DOMAIN payment.payment_provider AS smallint
    CONSTRAINT ck_payment_provider_supported CHECK (VALUE IN (1, 2));

-- PaymentOutcome: 1 = Settled, 2 = Overpayment.
CREATE DOMAIN payment.payment_outcome AS smallint
    CONSTRAINT ck_payment_outcome_supported CHECK (VALUE IN (1, 2));

-- RefundStatus: 1 = Pending.
CREATE DOMAIN payment.refund_status AS smallint
    CONSTRAINT ck_refund_status_supported CHECK (VALUE IN (1));

CREATE TABLE payment.payment_obligations (
    order_id uuid NOT NULL,
    amount payment.amount NOT NULL,
    currency payment.currency NOT NULL,
    CONSTRAINT pk_payment_obligations PRIMARY KEY (order_id)
);

-- An attempt is recorded before the provider is called, and its payment_attempt_id is the shop's reference sent to
-- the provider, e.g. PayU's extOrderId, so a confirmation always names an attempt that exists.
CREATE TABLE payment.payment_attempts (
    payment_attempt_id uuid NOT NULL,
    order_id uuid NOT NULL,
    provider payment.payment_provider NOT NULL,
    amount payment.amount NOT NULL,
    currency payment.currency NOT NULL,
    CONSTRAINT pk_payment_attempts PRIMARY KEY (payment_attempt_id),
    CONSTRAINT fk_payment_attempts_order_id
        FOREIGN KEY (order_id) REFERENCES payment.payment_obligations (order_id)
);

CREATE INDEX ix_payment_attempts_order_id
    ON payment.payment_attempts (order_id);

-- Whether an obligation is settled is not stored on it: it is settled when a payment with outcome Settled exists
-- for its order.
CREATE TABLE payment.payments (
    payment_id uuid NOT NULL,
    payment_attempt_id uuid NOT NULL,
    order_id uuid NOT NULL,
    provider payment.payment_provider NOT NULL,
    transaction_id text NOT NULL,
    amount payment.amount NOT NULL,
    currency payment.currency NOT NULL,
    outcome payment.payment_outcome NOT NULL,
    recorded_datetime_utc timestamptz NOT NULL,
    CONSTRAINT pk_payments PRIMARY KEY (payment_id),
    CONSTRAINT uq_payments_provider_transaction_id UNIQUE (provider, transaction_id),
    -- One attempt is one provider transaction: a payment of another transaction for the same attempt is a conflict.
    CONSTRAINT uq_payments_payment_attempt_id UNIQUE (payment_attempt_id),
    CONSTRAINT fk_payments_payment_attempt_id
        FOREIGN KEY (payment_attempt_id) REFERENCES payment.payment_attempts (payment_attempt_id),
    CONSTRAINT fk_payments_order_id
        FOREIGN KEY (order_id) REFERENCES payment.payment_obligations (order_id)
);

CREATE INDEX ix_payments_order_id
    ON payment.payments (order_id);

-- At most one settling payment per order. 1 = PaymentOutcome.Settled.
CREATE UNIQUE INDEX uq_payments_settled_order_id
    ON payment.payments (order_id)
    WHERE outcome = 1;

CREATE TABLE payment.refunds (
    refund_id uuid NOT NULL,
    payment_id uuid NOT NULL,
    amount payment.amount NOT NULL,
    currency payment.currency NOT NULL,
    status payment.refund_status NOT NULL,
    created_datetime_utc timestamptz NOT NULL,
    CONSTRAINT pk_refunds PRIMARY KEY (refund_id),
    CONSTRAINT uq_refunds_payment_id UNIQUE (payment_id),
    CONSTRAINT fk_refunds_payment_id
        FOREIGN KEY (payment_id) REFERENCES payment.payments (payment_id)
);

-- message_id is the only unique key. The envelope (message id, type, order, creation time) is stored in columns;
-- the fields of the message type are in payload, without foreign keys or indexes on them. The worker that handles
-- the outbox is outside the sample; its indexes and its columns for handling and failures come with it.
CREATE TABLE payment.outbox_messages (
    message_id uuid NOT NULL,
    message_type text NOT NULL,
    order_id uuid NOT NULL,
    payload jsonb NOT NULL,
    created_datetime_utc timestamptz NOT NULL,
    CONSTRAINT pk_outbox_messages PRIMARY KEY (message_id)
);

