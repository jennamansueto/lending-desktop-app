-- PKG_LENDING: business logic living in the database (legacy pattern).
-- Late fee policy per 2013 servicing agreement; payoff quote per note terms.

CREATE OR REPLACE PACKAGE PKG_LENDING AS
    FUNCTION CALC_LATE_FEE (
        p_payment_amt IN NUMBER,
        p_days_late   IN NUMBER
    ) RETURN NUMBER;

    FUNCTION GET_PAYOFF_AMOUNT (
        p_loan_id IN NUMBER,
        p_as_of   IN DATE
    ) RETURN NUMBER;
END PKG_LENDING;
/

CREATE OR REPLACE PACKAGE BODY PKG_LENDING AS

    -- BR: 10-day grace period; then 5% of payment, minimum $25, capped at $150.
    FUNCTION CALC_LATE_FEE (
        p_payment_amt IN NUMBER,
        p_days_late   IN NUMBER
    ) RETURN NUMBER IS
        v_fee NUMBER;
    BEGIN
        IF p_days_late <= 10 THEN
            RETURN 0;
        END IF;

        v_fee := ROUND(p_payment_amt * 0.05, 2);

        IF v_fee < 25 THEN
            v_fee := 25;
        ELSIF v_fee > 150 THEN
            v_fee := 150;
        END IF;

        RETURN v_fee;
    END CALC_LATE_FEE;

    -- BR: payoff = remaining principal + accrued interest since last due date
    -- (actual/365 simple interest) + unpaid late fees.
    FUNCTION GET_PAYOFF_AMOUNT (
        p_loan_id IN NUMBER,
        p_as_of   IN DATE
    ) RETURN NUMBER IS
        v_balance     NUMBER := 0;
        v_rate        NUMBER := 0;
        v_last_due    DATE;
        v_accrued     NUMBER := 0;
        v_late_fees   NUMBER := 0;
    BEGIN
        SELECT L.ANNUAL_RATE INTO v_rate FROM LOAN L WHERE L.LOAN_ID = p_loan_id;

        SELECT MIN(PS.BALANCE_AFTER), MAX(PS.DUE_DATE)
          INTO v_balance, v_last_due
          FROM PAYMENT_SCHEDULE PS
         WHERE PS.LOAN_ID = p_loan_id
           AND PS.DUE_DATE <= p_as_of;

        IF v_balance IS NULL THEN
            SELECT L.PRINCIPAL INTO v_balance FROM LOAN L WHERE L.LOAN_ID = p_loan_id;
            SELECT L.FUNDED_DATE INTO v_last_due FROM LOAN L WHERE L.LOAN_ID = p_loan_id;
        END IF;

        v_accrued := ROUND(v_balance * (v_rate / 100) * (p_as_of - v_last_due) / 365, 2);
        IF v_accrued < 0 THEN
            v_accrued := 0;
        END IF;

        SELECT NVL(SUM(P.LATE_FEE), 0)
          INTO v_late_fees
          FROM PAYMENT P
         WHERE P.LOAN_ID = p_loan_id;

        RETURN ROUND(v_balance + v_accrued + v_late_fees, 2);
    END GET_PAYOFF_AMOUNT;

END PKG_LENDING;
/
