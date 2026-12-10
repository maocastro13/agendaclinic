using System.Data;
using System.Globalization;
using AgendaClinic.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AgendaClinic.Infrastructure.Persistence;

/// <summary>Serializes writes per doctor with a transaction-scoped SQL Server application lock (<c>sp_getapplock</c>).</summary>
public sealed class SqlDoctorScheduleLock(AgendaDbContext db) : IDoctorScheduleLock
{
    private const int TimeoutMilliseconds = 10_000;

    private const string LockSql =
        "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout; SELECT @r;";

    /// <inheritdoc />
    public async Task<IDoctorLockScope> AcquireAsync(int doctorId, CancellationToken cancellationToken = default)
    {
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = LockSql;
            AddParameter(command, "@resource", $"doctor:{doctorId}");
            AddParameter(command, "@timeout", TimeoutMilliseconds);

            var result = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
            if (result < 0)
            {
                throw new ScheduleLockTimeoutException($"Could not obtain the agenda lock for doctor {doctorId} (sp_getapplock returned {result}).");
            }
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
            throw;
        }

        return new Scope(transaction);
    }

    private static void AddParameter(IDbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class Scope(IDbContextTransaction transaction) : IDoctorLockScope
    {
        private bool _committed;

        /// <inheritdoc />
        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            await transaction.CommitAsync(cancellationToken);
            _committed = true;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (!_committed)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            await transaction.DisposeAsync();
        }
    }
}
