-- Demo data: one open 50 PLN obligation and two PayU attempts of the same order, e.g. the buyer started the
-- payment twice. Paying both shows an overpayment.
-- The payment_attempt_id of each attempt is the extOrderId the shop sent to PayU.
-- Codes: currency 985 = PLN; provider 1 = PayU.
-- The script runs on every --seed-demo and only inserts missing rows. It never updates
-- existing rows, so registered payments, refunds and the obligation state are preserved.

INSERT INTO payment.payment_obligations (order_id, amount, currency)
VALUES ('11111111-1111-4111-8111-111111111111', 50.00, 985)
ON CONFLICT (order_id) DO NOTHING;

INSERT INTO payment.payment_attempts
    (payment_attempt_id, order_id, provider, amount, currency)
VALUES
    ('33333333-3333-4333-8333-333333333301', '11111111-1111-4111-8111-111111111111', 1, 50.00, 985),
    ('33333333-3333-4333-8333-333333333302', '11111111-1111-4111-8111-111111111111', 1, 50.00, 985)
ON CONFLICT (payment_attempt_id) DO NOTHING;
