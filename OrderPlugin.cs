// Copyright (c) Microsoft. All rights reserved.

using System.ComponentModel;

namespace Demo.Workflows.Declarative.MultiTurnCustomerSupport;

/// <summary>
/// Mock plugin simulating an order management system.
/// Provides lookup, status check, and refund capabilities for customer orders.
/// </summary>
internal sealed class OrderPlugin
{
    private readonly Dictionary<string, OrderRecord> _orders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ORD-10042"] = new()
        {
            OrderId = "ORD-10042",
            CustomerName = "Jane Smith",
            Status = "Delivered",
            Product = "Wireless Headphones Pro X3",
            OrderDate = "2026-03-25",
            DeliveryDate = "2026-04-01",
            Amount = 149.99m,
            TrackingNumber = "TRK-889921"
        },
        ["ORD-10078"] = new()
        {
            OrderId = "ORD-10078",
            CustomerName = "Alex Johnson",
            Status = "In Transit",
            Product = "Smart Home Hub v2",
            OrderDate = "2026-04-05",
            DeliveryDate = null,
            Amount = 89.99m,
            TrackingNumber = "TRK-992104"
        },
        ["ORD-10091"] = new()
        {
            OrderId = "ORD-10091",
            CustomerName = "Maria Garcia",
            Status = "Processing",
            Product = "Ergonomic Standing Desk",
            OrderDate = "2026-04-08",
            DeliveryDate = null,
            Amount = 499.99m,
            TrackingNumber = null
        }
    };

    [Description("Look up an order by its order number. Returns order details including status, product, and delivery information.")]
    public OrderRecord? LookupOrder(string orderNumber)
    {
        Trace(nameof(LookupOrder), orderNumber);
        _orders.TryGetValue(orderNumber, out OrderRecord? order);
        return order;
    }

    [Description("Check the current shipping status for an order by its tracking number.")]
    public string CheckShippingStatus(string trackingNumber)
    {
        Trace(nameof(CheckShippingStatus), trackingNumber);

        return trackingNumber.ToUpperInvariant() switch
        {
            "TRK-889921" => "Delivered on April 1, 2026. Signed by: J. Smith",
            "TRK-992104" => "In transit — last scanned at distribution center on April 8, 2026. Estimated delivery: April 11, 2026.",
            _ => "Tracking information not available for this number."
        };
    }

    [Description("Initiate a refund for a given order. Returns a refund confirmation number.")]
    public string InitiateRefund(string orderNumber, string reason)
    {
        Trace(nameof(InitiateRefund), $"{orderNumber} — {reason}");

        if (!_orders.TryGetValue(orderNumber, out OrderRecord? order))
        {
            return "Order not found. Unable to process refund.";
        }

        string refundId = $"REF-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        return $"Refund {refundId} initiated for order {orderNumber} (${order.Amount:F2}). Reason: {reason}. Expected processing time: 5-7 business days.";
    }

    [Description("Escalate a support case to a human agent. Returns a case number.")]
    public string EscalateToHuman(string orderNumber, string issueSummary, string attemptedSteps)
    {
        Trace(nameof(EscalateToHuman), orderNumber);

        string caseNumber = $"CASE-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        return $"Case {caseNumber} created. A support specialist will reach out within 2 hours. Reference: {orderNumber}";
    }

    private static void Trace(string functionName, string detail)
    {
        Console.ForegroundColor = ConsoleColor.DarkMagenta;
        try
        {
            Console.WriteLine($"\n  FUNCTION: {functionName}({detail})");
        }
        finally
        {
            Console.ResetColor();
        }
    }

    public sealed class OrderRecord
    {
        public string OrderId { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string Product { get; init; } = string.Empty;
        public string OrderDate { get; init; } = string.Empty;
        public string? DeliveryDate { get; init; }
        public decimal Amount { get; init; }
        public string? TrackingNumber { get; init; }
    }
}
