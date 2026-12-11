using System.Globalization;
using Asm.MooBank.Domain.Entities.Transactions;
using Asm.MooBank.Importers;
using Asm.MooBank.Institution.Macquarie.Domain;
using Asm.MooBank.Institution.Macquarie.Models;
using CsvHelper;
using Microsoft.Extensions.Logging;
using TransactionType = Asm.MooBank.TransactionType;

namespace Asm.MooBank.Institution.Macquarie.Importers;

internal partial class MacquarieImporter(ITransactionRawRepository transactionRawRepository, ITransactionRepository transactionRepository, ILogger<MacquarieImporter> logger) : IImporter
{
    private const string DateFormat = "dd MMM yyyy";

    public async Task<MooBank.Models.TransactionImportResult> Import(Guid instrumentId, Guid? institutionAccountId, Stream contents, CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(contents);
        using var csv = CsvReader.Create(reader, new CsvReaderOptions { Separator = ',' });
        var records = csv.GetRecords<MacquarieCsvRecord>().ToList();

        var rawTransactionEntities = new List<TransactionRaw>();

        var checkTransactions = await GetCheckTransactions(instrumentId, records, cancellationToken);

        int lineCount = 1;
        decimal? endBalance = null;
        DateOnly? previousDate = null;
        int sequenceNumber = 1;

        foreach (var record in records)
        {
            lineCount++;

            #region Validation
            if (!DateOnly.TryParseExact(record.TransactionDate, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly transactionTime))
            {
                logger.LogWarning("Incorrect date format at line {lineCount}: {date}", lineCount, record.TransactionDate);
                continue;
            }

            if (String.IsNullOrWhiteSpace(record.Details))
            {
                logger.LogWarning("Details not supplied at line {lineCount}", lineCount);
                continue;
            }

            if ((String.IsNullOrEmpty(record.Credit) && String.IsNullOrEmpty(record.Debit)) || (!String.IsNullOrEmpty(record.Credit) && !String.IsNullOrEmpty(record.Debit)))
            {
                logger.LogWarning("Credit or Debit amount not supplied at line {lineCount}", lineCount);
                continue;
            }

            decimal credit = 0;
            decimal debit = 0;

            if (!String.IsNullOrEmpty(record.Credit) && !Decimal.TryParse(record.Credit, NumberStyles.Currency, CultureInfo.InvariantCulture, out credit))
            {
                logger.LogWarning("Incorrect credit format at line {lineCount}: {credit}", lineCount, record.Credit);
                continue;
            }
            else if (!String.IsNullOrEmpty(record.Debit) && !Decimal.TryParse(record.Debit, NumberStyles.Currency, CultureInfo.InvariantCulture, out debit))
            {
                logger.LogWarning("Incorrect debit format at line {lineCount}: {debit}", lineCount, record.Debit);
                continue;
            }

            TransactionType transactionType = !String.IsNullOrEmpty(record.Credit) ? TransactionType.Credit : TransactionType.Debit;

            if (String.IsNullOrEmpty(record.Balance))
            {
                // Assume this is a pending transaction and ignore.
                continue;
            }
            if (!Decimal.TryParse(record.Balance, NumberStyles.Currency, CultureInfo.InvariantCulture, out decimal balance))
            {
                logger.LogWarning("Incorrect balance format at line {lineCount}: {balance}", lineCount, record.Balance);
                continue;
            }

            #endregion

            endBalance ??= balance;

            var sameTransaction = checkTransactions.Where(t => IsSameDescription(t, record) && t.Date == transactionTime && t.Debit == debit && t.Credit == credit).ToList();

            if (sameTransaction.Any(t => t.Balance == balance))
            {
                logger.LogInformation("Duplicate transaction found {details} {date}", record.Details, transactionTime);
                continue;
            }
            else if (sameTransaction.Count > 0)
            {
                TransactionRaw? existing = null;

                foreach (var details in sameTransaction.Select(t => t.Details ?? record.Details).Distinct())
                {
                    existing = await transactionRawRepository.GetZeroBalance(instrumentId, details, transactionTime, debit, credit, cancellationToken);
                    if (existing is not null) break;
                }

                if (existing is not null)
                {
                    existing.Balance = balance;

                    logger.LogInformation("Pending Transaction found and updated {details} {date}", record.Details, transactionTime);
                    continue;
                }

                // No matching pending transaction - this is a genuinely new transaction with
                // identical details, date and amount, so fall through and insert it as new.
            }

            // Track sequence within each date - reset when date changes
            // CSV is descending, so we subtract from 59 to preserve order when sorted ascending
            if (previousDate != transactionTime)
            {
                sequenceNumber = 1;
                previousDate = transactionTime;
            }
            sequenceNumber++;

            Transaction transaction = Transaction.Create(
                instrumentId,
                null, // No card holder info available yet
                transactionType == TransactionType.Credit ? credit : -Math.Abs(debit),
                GetDetails(record.Details, record.Subcategory),
                transactionTime.ToStartOfDay(),
                record.Subcategory == "Transfers" ? MooBank.TransactionSubType.Transfer : null, // No sub-type yet
                "Macquarie Import",
                institutionAccountId,
                transactionType: transactionType
           );

            transaction.Extra = new TransactionExtra
            {
                Category = record.Category,
                Subcategory = record.Subcategory,
                Tags = record.Tags,
                Notes = record.Notes,
                OriginalDescription = record.OriginalDescription,
            };

            var transactionRaw = new TransactionRaw
            {
                AccountId = instrumentId,
                Balance = balance,
                Credit = credit,
                Date = transactionTime,
                Debit = debit,
                Details = record.Details,
                Account = record.Account,
                Category = record.Category,
                Subcategory = record.Subcategory,
                Tags = record.Tags,
                Notes = record.Notes,
                OriginalDescription = record.OriginalDescription,
                SequenceNumber = sequenceNumber,
                Imported = DateTime.Now,
                Transaction = transaction,
            };

            rawTransactionEntities.Add(transactionRaw);
        }

        transactionRawRepository.AddRange(rawTransactionEntities);

        return new MooBank.Models.TransactionImportResult(rawTransactionEntities.Select(r => r.Transaction), endBalance);
    }

    public async Task Reprocess(Guid instrumentId, Guid institutionAccountId, CancellationToken cancellationToken = default)
    {
        var transactionIds = (await transactionRepository.GetTransactionIds(instrumentId, institutionAccountId, cancellationToken)).ToHashSet();

        var rawTransactions = await transactionRawRepository.GetAll(instrumentId, cancellationToken);
        var processed = rawTransactions.Where(t => t.TransactionId != null && transactionIds.Contains(t.TransactionId.Value));

        foreach (var raw in processed)
        {
            raw.Transaction.TransactionType = raw.Credit > 0 ? TransactionType.Credit : TransactionType.Debit;
            raw.Transaction.Amount = raw.Credit > 0 ? raw.Transaction.Amount : -Math.Abs(raw.Debit!.Value);
            raw.Transaction.Description = GetDetails(raw.Details, raw.Subcategory);
            raw.Transaction.TransactionTime = raw.Date.ToStartOfDay();
            raw.Transaction.Extra = new TransactionExtra
            {
                Category = raw.Category,
                Subcategory = raw.Subcategory,
                Tags = raw.Tags,
                Notes = raw.Notes,
                OriginalDescription = raw.OriginalDescription,
            };
        }
    }

    /// <summary>
    /// Loads the existing raw transactions that fall within the date range of the file being imported,
    /// projected down to only the fields needed for duplicate detection.
    /// </summary>
    private async Task<IReadOnlyCollection<TransactionRawSummary>> GetCheckTransactions(Guid instrumentId, IEnumerable<MacquarieCsvRecord> records, CancellationToken cancellationToken)
    {
        List<DateOnly> dates = [];

        foreach (var record in records)
        {
            if (DateOnly.TryParseExact(record.TransactionDate, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            {
                dates.Add(date);
            }
        }

        if (dates.Count == 0) return [];

        return (await transactionRawRepository.GetSummaries(instrumentId, dates.Min(), dates.Max(), cancellationToken)).ToList();
    }

    /// <summary>
    /// Macquarie rewrites a transfer's Details between exports (a linked account's nickname one day, its number the next), but not its Original Description.
    /// </summary>
    private static bool IsSameDescription(TransactionRawSummary existing, MacquarieCsvRecord record) =>
        existing.Details == record.Details ||
        (!String.IsNullOrEmpty(existing.OriginalDescription) && existing.OriginalDescription == record.OriginalDescription);

    private static string? GetDetails(string? details, string? subcategory) =>
        details switch
        {
            "Payment" => $"{details} - {subcategory}",
            _ => details,
        };
}
