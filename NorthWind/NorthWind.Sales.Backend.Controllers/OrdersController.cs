using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NorthWind.Sales.Backend.Repositories.Interfaces;
using NorthWind.Sales.Backend.Repositories.Odoo;
using NorthWind.Sales.Backend.Repositories.Odoo.Dtos;

namespace NorthWind.Sales.Backend.Controllers.Admin;

public class CreateOrderRequestDto
{
    public string CustomerId { get; set; } = string.Empty;
    public string? ShipAddress { get; set; }
    public string? ShipCity { get; set; }
    public string? ShipCountry { get; set; }
    public string? ShipPostalCode { get; set; }
    public List<CreateOrderDetailItemDto> OrderDetails { get; set; } = new();
}

public class CreateOrderDetailItemDto
{
    public int ProductId { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public static class OrdersController
{
    public static WebApplication UseOrdersController(this WebApplication app)
    {
        app.MapPost("/api/orders", CreateOrder);
        app.MapGet("/api/orders", GetAllOrders);
        app.MapGet("/api/orders/{id:int}", GetOrderById);
        app.MapGet("/api/orders/{id:int}/details", GetOrderDetails);
        app.MapGet("/api/orders/customer/{customerId}", GetOrdersByCustomer);
        return app;
    }

    public static async Task<IResult> CreateOrder(
        [FromBody] CreateOrderRequestDto request,
        IOdooService odoo)
    {
        try
        {
            if (request == null || request.OrderDetails == null || request.OrderDetails.Count == 0)
            {
                return Results.BadRequest(new { error = "No se puede confirmar un pedido sin artículos." });
            }

            foreach (var item in request.OrderDetails)
            {
                if (item.Quantity <= 0)
                {
                    return Results.BadRequest(new { error = "No se admiten cantidades menores o iguales a cero en el pedido." });
                }
            }

            var items = request.OrderDetails
                .Select(d => (d.ProductId, d.Quantity, d.UnitPrice))
                .ToList();

            var odooOrderId = await odoo.CreateOrderAsync(
                request.CustomerId,
                request.ShipAddress,
                request.ShipCity,
                request.ShipCountry,
                request.ShipPostalCode,
                items);

            return Results.Created($"/api/orders/{odooOrderId}", new
            {
                id = odooOrderId,
                orderId = odooOrderId,
                message = "Pedido registrado exitosamente en Odoo Community.",
                status = "draft"
            });
        }
        catch (ArgumentException aex)
        {
            return Results.BadRequest(new { error = aex.Message });
        }
        // resumen de cambio: devolver error 400 cuando el cliente esta bloqueado o se bloquea por regla de compra
        catch (InvalidOperationException ioex)
        {
            return Results.BadRequest(new { error = ioex.Message, bloqueado = true });
        }
        catch (Exception ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: 500);
        }
    }

    static async Task<IResult> GetOrdersByCustomer(
        string customerId,
        IOdooService odoo,
        INorthWindSalesQueriesDataContext queries)
    {
        try
        {
            var odooOrders = await odoo.GetOrdersByCustomerAsync(customerId);
            if (odooOrders.Count > 0)
            {
                return Results.Ok(odooOrders);
            }
        }
        catch {}

        try
        {
            var list = await queries.GetAllOrdersAsync();
            var customerOrders = list.Where(o => o.CustomerId == customerId).ToList();
            return Results.Ok(customerOrders);
        }
        catch (Exception ex)
        {
            return Results.Problem(detail: ex.ToString(), statusCode: 500);
        }
    }

    static async Task<IResult> GetAllOrders(
        IOdooService odoo,
        INorthWindSalesQueriesDataContext queries)
    {
        try
        {
            var odooOrders = await odoo.GetAllOrdersAsync();
            if (odooOrders.Count > 0)
            {
                return Results.Ok(odooOrders);
            }
        }
        catch {}

        var list = await queries.GetAllOrdersAsync();
        return Results.Ok(list);
    }

    static async Task<IResult> GetOrderById(
        int id,
        IOdooService odoo,
        INorthWindSalesQueriesDataContext queries)
    {
        try
        {
            var odooOrder = await odoo.GetOrderByIdAsync(id);
            if (odooOrder != null)
            {
                return Results.Ok(odooOrder);
            }
        }
        catch {}

        try
        {
            var order = await queries.GetOrderByIdAsync(id);
            if (order == null) return Results.NotFound();
            return Results.Ok(order);
        }
        catch (Exception ex)
        {
            return Results.Problem(detail: ex.ToString(), statusCode: 500);
        }
    }

    static async Task<IResult> GetOrderDetails(
        int id,
        IOdooService odoo,
        INorthWindSalesQueriesDataContext queries)
    {
        try
        {
            var odooOrder = await odoo.GetOrderByIdAsync(id);
            if (odooOrder != null)
            {
                return Results.Ok(new { order = odooOrder });
            }

            var order = await queries.GetOrderByIdAsync(id);
            if (order == null) return Results.NotFound();

            return Results.Ok(new { order });
        }
        catch (Exception ex)
        {
            return Results.Problem(detail: ex.ToString(), statusCode: 500);
        }
    }
}
