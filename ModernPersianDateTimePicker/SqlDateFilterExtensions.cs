using System;
using System.Data;
using System.Data.Common;

namespace ModernPersianDateTimePicker
{
    /// <summary>Helpers for building parameterized SQL date range predicates.</summary>
    public static class SqlDateFilterExtensions
    {
        public static void AddDateRangeParameters(this DbCommand command, string fromParameter,
            string toExclusiveParameter, PersianDateRange range, DbType dbType = DbType.DateTime2)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            AddParameter(command, fromParameter, range.StartInclusive, dbType);
            AddParameter(command, toExclusiveParameter, range.EndExclusive, dbType);
        }

        private static void AddParameter(DbCommand command, string name, DateTime value, DbType type)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.DbType = type;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
