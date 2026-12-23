namespace Solvix.UnitTests.Phase12;

using Solvix.Modules.Billing.Application;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Tenancy;
using Xunit;

public sealed class InvoiceHtmlRendererTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static string Render(InvoiceStatus status, SellerOptions seller, string? billTo = "Billing Name Ltd") => InvoiceHtmlRenderer.Render(
        new InvoiceDetailsDto(
            new InvoiceDto(Guid.NewGuid(), "INV-000007", status, InvoicePurpose.PlanChange, "USD", 4900, 0, 4900, Now, Now.AddDays(14), null, Now, Now.AddMonths(1), "starter", BillingInterval.Monthly),
            [], billTo, null, null, null, 0),
        seller,
        new TenantDescriptor(Guid.NewGuid(), "acme", "Acme & Co", TenantStatus.Active));

    [Theory]
    [InlineData(InvoiceStatus.Open)]
    [InlineData(InvoiceStatus.Paid)]
    public void Bank_details_are_printed_line_by_line_with_a_reference_that_names_the_customer(InvoiceStatus status)
    {
        var html = Render(status, new SellerOptions { Address = "1 Street | City", PaymentDetails = "Bank: A & B | IBAN: DE00 1234 |\n BIC: <b>X</b>" });

        Assert.Contains("Bank: A &amp; B<br>IBAN: DE00 1234<br>BIC: &lt;b&gt;X&lt;/b&gt;<br>Reference: <strong>INV-000007 acme</strong>", html, StringComparison.Ordinal);
        Assert.Contains("1 Street<br>City", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_company_name_is_used_until_the_customer_enters_billing_details()
    {
        Assert.Contains("Billing Name Ltd", Render(InvoiceStatus.Open, new SellerOptions()), StringComparison.Ordinal);
        Assert.Contains("<strong>Bill to</strong><br>Acme &amp; Co", Render(InvoiceStatus.Open, new SellerOptions(), billTo: null), StringComparison.Ordinal);
    }

    [Fact]
    public void Nobody_is_asked_to_pay_a_void_invoice_or_shown_an_empty_section()
    {
        Assert.DoesNotContain("Bank transfer", Render(InvoiceStatus.Void, new SellerOptions { PaymentDetails = "IBAN: 1" }), StringComparison.Ordinal);
        Assert.DoesNotContain("Bank transfer", Render(InvoiceStatus.Open, new SellerOptions { PaymentDetails = " " }), StringComparison.Ordinal);
    }
}
