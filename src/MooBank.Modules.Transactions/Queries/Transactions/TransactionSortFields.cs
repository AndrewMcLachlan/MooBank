namespace Asm.MooBank.Modules.Transactions.Queries.Transactions;

internal static class TransactionSortFields
{
    public static string? Map(string? field) => field switch
    {
        "AccountHolderName" => "User.FirstName",
        "AccountName" => "Account.Name",
        _ => field,
    };
}
