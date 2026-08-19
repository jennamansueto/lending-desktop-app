using System;
using System.Collections.Generic;

namespace Contoso.LendingDesk.Core
{
    /// <summary>
    /// Pricing and amortization calculations. Originally written by the lending
    /// operations team in 2009; do not change rounding behavior without sign-off
    /// from Finance (see ticket LEND-4471).
    /// </summary>
    public static class LoanCalculator
    {
        public const decimal RateFloor = 4.00m;
        public const decimal RateCeiling = 12.50m;

        // Base rates last reviewed 2014-06-30 per pricing committee memo.
        public static decimal GetBaseRate(string productType)
        {
            switch (productType)
            {
                case "TERM": return 6.50m;
                case "LOC": return 7.25m;
                case "EQUIP": return 6.90m;
                default: throw new ArgumentException("Unknown product type: " + productType);
            }
        }

        public static decimal GetRiskSpread(int creditScore)
        {
            if (creditScore >= 760) return 0.00m;
            if (creditScore >= 720) return 0.35m;
            if (creditScore >= 680) return 0.85m;
            if (creditScore >= 640) return 1.60m;
            return 2.75m;
        }

        public static decimal GetLtvAdjustment(decimal ltv)
        {
            if (ltv <= 0.60m) return -0.15m;
            if (ltv <= 0.75m) return 0.00m;
            if (ltv <= 0.85m) return 0.40m;
            return 0.90m;
        }

        public static decimal GetRelationshipDiscount(decimal depositBalance)
        {
            if (depositBalance >= 250000m) return 0.25m;
            if (depositBalance >= 100000m) return 0.10m;
            return 0.00m;
        }

        public static decimal PriceRate(string productType, int creditScore, decimal ltv, decimal depositBalance)
        {
            decimal rate = GetBaseRate(productType)
                           + GetRiskSpread(creditScore)
                           + GetLtvAdjustment(ltv)
                           - GetRelationshipDiscount(depositBalance);
            if (rate < RateFloor) rate = RateFloor;
            if (rate > RateCeiling) rate = RateCeiling;
            return Math.Round(rate, 2, MidpointRounding.AwayFromZero);
        }

        public static decimal CalcOriginationFee(decimal amount, string productType)
        {
            decimal fee;
            switch (productType)
            {
                case "TERM":
                    fee = Math.Round(amount * 0.0100m, 2, MidpointRounding.AwayFromZero);
                    if (fee < 500m) fee = 500m;
                    if (fee > 25000m) fee = 25000m;
                    break;
                case "LOC":
                    fee = Math.Round(amount * 0.0075m, 2, MidpointRounding.AwayFromZero);
                    if (fee < 350m) fee = 350m;
                    break;
                case "EQUIP":
                    fee = Math.Round(amount * 0.0125m, 2, MidpointRounding.AwayFromZero);
                    if (fee < 500m) fee = 500m;
                    break;
                default:
                    throw new ArgumentException("Unknown product type: " + productType);
            }
            return fee;
        }

        public static decimal MonthlyPayment(decimal principal, decimal annualRatePct, int termMonths)
        {
            if (termMonths <= 0) throw new ArgumentException("termMonths must be positive");
            if (annualRatePct == 0m)
                return Math.Round(principal / termMonths, 2, MidpointRounding.AwayFromZero);

            decimal i = annualRatePct / 100m / 12m;
            // (1+i)^n via double is what the original VB6 code did; kept for
            // penny-for-penny compatibility with historical statements.
            decimal pow = (decimal)Math.Pow((double)(1m + i), termMonths);
            decimal payment = principal * i * pow / (pow - 1m);
            return Math.Round(payment, 2, MidpointRounding.AwayFromZero);
        }

        public static List<AmortizationRow> BuildSchedule(decimal principal, decimal annualRatePct, int termMonths)
        {
            var rows = new List<AmortizationRow>();
            decimal payment = MonthlyPayment(principal, annualRatePct, termMonths);
            decimal i = annualRatePct / 100m / 12m;
            decimal balance = principal;

            for (int period = 1; period <= termMonths; period++)
            {
                decimal interest = Math.Round(balance * i, 2, MidpointRounding.AwayFromZero);
                decimal principalPortion = payment - interest;
                decimal actualPayment = payment;

                if (period == termMonths || principalPortion >= balance)
                {
                    // Final payment absorbs rounding drift.
                    principalPortion = balance;
                    actualPayment = balance + interest;
                }

                balance -= principalPortion;
                rows.Add(new AmortizationRow
                {
                    Period = period,
                    Payment = Math.Round(actualPayment, 2, MidpointRounding.AwayFromZero),
                    Interest = interest,
                    Principal = Math.Round(principalPortion, 2, MidpointRounding.AwayFromZero),
                    Balance = Math.Round(balance, 2, MidpointRounding.AwayFromZero)
                });

                if (balance <= 0m) break;
            }
            return rows;
        }
    }

    public class AmortizationRow
    {
        public int Period { get; set; }
        public decimal Payment { get; set; }
        public decimal Interest { get; set; }
        public decimal Principal { get; set; }
        public decimal Balance { get; set; }
    }
}
