-- Parity corpus fixtures (NOT part of the demo seed data).
--
-- These rows exist purely so the parity corpus can exercise legacy code paths
-- that the demo seed data does not reach:
--   * borrowers sitting exactly on every pre-qualification credit-score
--     threshold, so BorrowerLookupForm's hint can be executed (not derived)
--     at each boundary;
--   * borrowers whose years-in-business/score combination exposes the
--     divergence between the lookup screen's hint and the application screen;
--   * loans with NO PAYMENT_SCHEDULE rows (and one with a 0% rate), which is
--     the only way to reach PKG_LENDING.GET_PAYOFF_AMOUNT's NULL-balance
--     fallback branch and its negative-accrual clamp.
--
-- All IDs are >= 9000 and all names/tax ids are prefixed so the fixtures can
-- never collide with (or be mistaken for) the seed data in database/seed/.
--
-- Idempotent: re-running deletes and re-inserts the fixture rows only.
-- Every statement below must be a single-line statement ending in ';' —
-- ParityCorpusGenerator reads and executes this file statement by statement.

DELETE FROM PAYMENT WHERE PAYMENT_ID >= 99000;
DELETE FROM PAYMENT_SCHEDULE WHERE LOAN_ID >= 9000;
DELETE FROM LOAN WHERE LOAN_ID >= 9000;
DELETE FROM LOAN_APPLICATION WHERE BORROWER_ID >= 9000;
DELETE FROM BORROWER WHERE BORROWER_ID >= 9000;

INSERT INTO BORROWER VALUES (9001, 'ZZ PARITY PREQUAL SCORE 300', '99-0009001', 300, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9002, 'ZZ PARITY PREQUAL SCORE 619', '99-0009002', 619, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9003, 'ZZ PARITY PREQUAL SCORE 620', '99-0009003', 620, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9004, 'ZZ PARITY PREQUAL SCORE 621', '99-0009004', 621, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9005, 'ZZ PARITY PREQUAL SCORE 639', '99-0009005', 639, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9006, 'ZZ PARITY PREQUAL SCORE 640', '99-0009006', 640, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9007, 'ZZ PARITY PREQUAL SCORE 641', '99-0009007', 641, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9008, 'ZZ PARITY PREQUAL SCORE 659', '99-0009008', 659, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9009, 'ZZ PARITY PREQUAL SCORE 660', '99-0009009', 660, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9010, 'ZZ PARITY PREQUAL SCORE 661', '99-0009010', 661, 0, 5, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9011, 'ZZ PARITY PREQUAL SCORE 850', '99-0009011', 850, 0, 5, DATE '2015-01-01');

INSERT INTO BORROWER VALUES (9020, 'ZZ PARITY DIVERGENCE YIB 0', '99-0009020', 700, 0, 0, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9021, 'ZZ PARITY DIVERGENCE YIB 1', '99-0009021', 700, 0, 1, DATE '2015-01-01');
INSERT INTO BORROWER VALUES (9022, 'ZZ PARITY DIVERGENCE YIB 2', '99-0009022', 700, 0, 2, DATE '2015-01-01');

INSERT INTO BORROWER VALUES (9030, 'ZZ PARITY SERVICING BORROWER', '99-0009030', 700, 0, 10, DATE '2015-01-01');

INSERT INTO LOAN VALUES (9001, NULL, 9030, 'TERM', 250000.00, 0.000, 60, 2500.00, DATE '2022-06-15', 'ACTIVE');
INSERT INTO LOAN VALUES (9002, NULL, 9030, 'TERM', 300000.00, 7.500, 60, 3000.00, DATE '2022-06-15', 'ACTIVE');
INSERT INTO PAYMENT VALUES (99001, 9002, 1, DATE '2022-07-30', 6009.24, 15, 150.00);

COMMIT;
