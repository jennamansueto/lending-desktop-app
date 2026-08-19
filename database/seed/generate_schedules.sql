-- Populates PAYMENT_SCHEDULE for seeded loans using the same annuity math the
-- desktop client uses (per-period interest rounding, final payment absorbs drift).
DECLARE
    PROCEDURE build_schedule(p_loan_id NUMBER) IS
        v_principal  NUMBER;
        v_rate       NUMBER;
        v_term       NUMBER;
        v_funded     DATE;
        v_i          NUMBER;
        v_payment    NUMBER;
        v_balance    NUMBER;
        v_interest   NUMBER;
        v_princ_part NUMBER;
        v_actual_pmt NUMBER;
    BEGIN
        SELECT PRINCIPAL, ANNUAL_RATE, TERM_MONTHS, FUNDED_DATE
          INTO v_principal, v_rate, v_term, v_funded
          FROM LOAN WHERE LOAN_ID = p_loan_id;

        v_i := v_rate / 100 / 12;
        IF v_i = 0 THEN
            v_payment := ROUND(v_principal / v_term, 2);
        ELSE
            v_payment := ROUND(v_principal * v_i * POWER(1 + v_i, v_term) / (POWER(1 + v_i, v_term) - 1), 2);
        END IF;

        v_balance := v_principal;
        FOR p IN 1 .. v_term LOOP
            v_interest := ROUND(v_balance * v_i, 2);
            v_princ_part := v_payment - v_interest;
            v_actual_pmt := v_payment;
            IF p = v_term OR v_princ_part >= v_balance THEN
                v_princ_part := v_balance;
                v_actual_pmt := v_balance + v_interest;
            END IF;
            v_balance := v_balance - v_princ_part;

            INSERT INTO PAYMENT_SCHEDULE VALUES (
                p_loan_id, p, ADD_MONTHS(v_funded, p),
                ROUND(v_actual_pmt, 2), v_interest, ROUND(v_princ_part, 2), ROUND(v_balance, 2));

            EXIT WHEN v_balance <= 0;
        END LOOP;
    END;
BEGIN
    FOR l IN (SELECT LOAN_ID FROM LOAN) LOOP
        build_schedule(l.LOAN_ID);
    END LOOP;
    COMMIT;
END;
/
