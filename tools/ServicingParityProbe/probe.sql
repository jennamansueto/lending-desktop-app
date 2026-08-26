-- Executes the in-database servicing rules across a boundary matrix and prints one
-- pipe-delimited row per case. The rules live in PL/SQL, so the only way to obtain a
-- behavioural contract for them is to run them: this is the E6 evidence source.
SET HEADING OFF
SET FEEDBACK OFF
SET PAGESIZE 0
SET LINESIZE 400
SET TRIMSPOOL ON
SET SERVEROUTPUT ON

DECLARE
    TYPE amt_list IS TABLE OF NUMBER;
    TYPE day_list IS TABLE OF NUMBER;
    v_amounts amt_list := amt_list(100, 400, 500, 501, 1000, 2500, 3000, 3001, 12500, 50000);
    -- Boundaries of the grace period, plus values either side of the fee floor and cap.
    v_days    day_list := day_list(0, 1, 9, 10, 11, 30, 90, 365);
    v_fee     NUMBER;
BEGIN
    FOR i IN 1 .. v_amounts.COUNT LOOP
        FOR d IN 1 .. v_days.COUNT LOOP
            v_fee := PKG_LENDING.CALC_LATE_FEE(v_amounts(i), v_days(d));
            DBMS_OUTPUT.PUT_LINE('CALC_LATE_FEE|paymentAmount=' || TO_CHAR(v_amounts(i)) ||
                                 ';daysLate=' || TO_CHAR(v_days(d)) || '|' || TO_CHAR(v_fee));
        END LOOP;
    END LOOP;
END;
/

DECLARE
    v_payoff NUMBER;
    v_date   DATE;
BEGIN
    FOR l IN (SELECT loan_id, funded_date FROM loan ORDER BY loan_id) LOOP
        FOR o IN 1 .. 4 LOOP
            -- 0, 30, 180 and 365 days after funding: before, during and after amortization.
            v_date := l.funded_date + CASE o WHEN 1 THEN 0 WHEN 2 THEN 30 WHEN 3 THEN 180 ELSE 365 END;
            v_payoff := PKG_LENDING.GET_PAYOFF_AMOUNT(l.loan_id, v_date);
            DBMS_OUTPUT.PUT_LINE('GET_PAYOFF_AMOUNT|loanId=' || TO_CHAR(l.loan_id) ||
                                 ';asOfDate=' || TO_CHAR(v_date, 'YYYY-MM-DD') || '|' || TO_CHAR(v_payoff));
        END LOOP;
    END LOOP;
END;
/

EXIT
