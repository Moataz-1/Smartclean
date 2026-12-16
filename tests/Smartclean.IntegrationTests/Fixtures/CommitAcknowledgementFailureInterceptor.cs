using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class CommitAcknowledgementFailureInterceptor
    : DbTransactionInterceptor
{
    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) =>
        Task.FromException(
            new IOException("Simulated commit acknowledgement failure."));
}
