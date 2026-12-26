using FluentValidation;

namespace Asm.MooBank.Modules.Stocks.Commands.Transactions;

public class CreateValidator : AbstractValidator<Create>
{
    public CreateValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();

        When(x => x.Kind == StockTransactionKind.Trade, () =>
        {
            RuleFor(x => x.Amount).Null().WithMessage("Amount is only allowed for a dividend");
        });

        When(x => x.Kind == StockTransactionKind.DividendReinvestment, () =>
        {
            RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("Quantity must be greater than zero");
            RuleFor(x => x.Price).GreaterThan(0).WithMessage("Price must be greater than zero");
            RuleFor(x => x.Amount).Null().WithMessage("Amount is only allowed for a dividend");
        });

        When(x => x.Kind == StockTransactionKind.Dividend, () =>
        {
            RuleFor(x => x.Amount).NotNull().GreaterThan(0).WithMessage("Amount must be greater than zero");
            RuleFor(x => x.Quantity).Equal(0).WithMessage("Quantity must be zero for a dividend");
            RuleFor(x => x.Price).Equal(0).WithMessage("Price must be zero for a dividend");
            RuleFor(x => x.Fees).Equal(0).WithMessage("Fees must be zero for a dividend");
        });
    }
}

public class UpdateKindValidator : AbstractValidator<UpdateKind>
{
    public UpdateKindValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
    }
}
