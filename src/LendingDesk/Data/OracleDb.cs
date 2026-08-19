using System;
using System.Configuration;
using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Contoso.LendingDesk.Data
{
    public static class OracleDb
    {
        public static string ConnectionString
        {
            get
            {
                var cs = ConfigurationManager.ConnectionStrings["LendingDb"];
                if (cs == null) throw new InvalidOperationException("LendingDb connection string missing from app.config");
                return cs.ConnectionString;
            }
        }

        public static OracleConnection Open()
        {
            var conn = new OracleConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        public static DataTable Query(string sql, params OracleParameter[] parameters)
        {
            using (var conn = Open())
            using (var cmd = new OracleCommand(sql, conn))
            {
                cmd.BindByName = true;
                foreach (var p in parameters) cmd.Parameters.Add(p);
                var table = new DataTable();
                using (var adapter = new OracleDataAdapter(cmd))
                {
                    adapter.Fill(table);
                }
                return table;
            }
        }

        public static int Execute(string sql, params OracleParameter[] parameters)
        {
            using (var conn = Open())
            using (var cmd = new OracleCommand(sql, conn))
            {
                cmd.BindByName = true;
                foreach (var p in parameters) cmd.Parameters.Add(p);
                return cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Calls PKG_LENDING.CALC_LATE_FEE stored function in the database.</summary>
        public static decimal CalcLateFee(decimal paymentAmount, int daysLate)
        {
            using (var conn = Open())
            using (var cmd = new OracleCommand("PKG_LENDING.CALC_LATE_FEE", conn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                var ret = new OracleParameter("RETURN_VALUE", OracleDbType.Decimal, ParameterDirection.ReturnValue);
                cmd.Parameters.Add(ret);
                cmd.Parameters.Add(new OracleParameter("p_payment_amt", OracleDbType.Decimal) { Value = paymentAmount });
                cmd.Parameters.Add(new OracleParameter("p_days_late", OracleDbType.Int32) { Value = daysLate });
                cmd.ExecuteNonQuery();
                return Convert.ToDecimal(ret.Value.ToString());
            }
        }

        /// <summary>Calls PKG_LENDING.GET_PAYOFF_AMOUNT stored function in the database.</summary>
        public static decimal GetPayoffAmount(int loanId, DateTime asOfDate)
        {
            using (var conn = Open())
            using (var cmd = new OracleCommand("PKG_LENDING.GET_PAYOFF_AMOUNT", conn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                var ret = new OracleParameter("RETURN_VALUE", OracleDbType.Decimal, ParameterDirection.ReturnValue);
                cmd.Parameters.Add(ret);
                cmd.Parameters.Add(new OracleParameter("p_loan_id", OracleDbType.Int32) { Value = loanId });
                cmd.Parameters.Add(new OracleParameter("p_as_of", OracleDbType.Date) { Value = asOfDate });
                cmd.ExecuteNonQuery();
                return Convert.ToDecimal(ret.Value.ToString());
            }
        }
    }
}
