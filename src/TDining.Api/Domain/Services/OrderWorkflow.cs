using TDining.Api.Domain.Entities;

namespace TDining.Api.Domain.Services;

// The order is the durable workflow instance; no separate state can drift from it.
public static class OrderWorkflow
{
    public static IReadOnlyList<string> AvailableActions(Order order)
    {
        var actions = new List<string>();
        if (order.Status is OrderStatus.Closed or OrderStatus.Cancelled) return actions;
        if (order.PaidAmountVnd == 0)
        {
            actions.Add("cancel");
            actions.Add("add-item");
            if (order.Lines.Count > 0) actions.Add("remove-item");
        }
        if (order.Status == OrderStatus.New && order.Lines.Count > 0) actions.Add("send-to-kitchen");
        if (order.Status == OrderStatus.Preparing) actions.Add("mark-served");
        if (order.Lines.Count > 0 && !order.IsFullyPaid) actions.Add("pay");
        if (order.Lines.Count > 0 && order.IsFullyPaid) actions.Add("close");
        return actions;
    }

    public static void SendToKitchen(Order order) => order.SendToKitchen();
    public static void MarkServed(Order order) => order.MarkServed();
    public static void Close(Order order) => order.Close();
}
