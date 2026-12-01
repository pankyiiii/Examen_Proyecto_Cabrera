using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NorthWind.Sales.Backend.Repositories.Odoo.Dtos;
using NorthWind.Sales.Backend.Repositories.Options;

namespace NorthWind.Sales.Backend.Repositories.Odoo;

public class OdooService : IOdooService
{
    private readonly HttpClient _httpClient;
    private readonly OdooOptions _options;
    private readonly ILogger<OdooService> _logger;
    private int? _authenticatedUid;

    public OdooService(
        HttpClient httpClient,
        IOptions<OdooOptions> options,
        ILogger<OdooService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;

        if (string.IsNullOrEmpty(_httpClient.BaseAddress?.ToString()))
        {
            _httpClient.BaseAddress = new Uri(_options.Url.TrimEnd('/') + "/");
        }
    }

    public async Task<int> AuthenticateAsync() => await EnsureAuthenticatedAsync();

    private async Task<int> EnsureAuthenticatedAsync()
    {
        if (_authenticatedUid.HasValue && _authenticatedUid.Value > 0)
        {
            return _authenticatedUid.Value;
        }

        try
        {
            var authPayload = new
            {
                jsonrpc = "2.0",
                method = "call",
                params_ = new
                {
                    service = "common",
                    method = "authenticate",
                    args = new object[]
                    {
                        _options.Database,
                        _options.Username,
                        _options.Password,
                        new { }
                    }
                },
                id = 1
            };

            var json = JsonSerializer.Serialize(authPayload)
                .Replace("\"params_\":", "\"params\":");

            var response = await _httpClient.PostAsync("jsonrpc",
                new StringContent(json, Encoding.UTF8, "application/json"));

            response.EnsureSuccessStatusCode();
            var content = await response.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(content);

            var uid = node?["result"]?.GetValue<int>();
            if (uid.HasValue && uid.Value > 0)
            {
                _authenticatedUid = uid.Value;
                _logger.LogInformation("Authenticated with Odoo successfully. UID: {Uid}", uid.Value);
                return uid.Value;
            }

            throw new InvalidOperationException($"Odoo authentication failed: {content}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to authenticate with Odoo at {Url}", _options.Url);
            throw;
        }
    }

    private async Task<JsonNode?> CallExecuteKwAsync(
        string model,
        string method,
        object[] args,
        object? kwargs = null)
    {
        var uid = await EnsureAuthenticatedAsync();

        var callArgs = new List<object>
        {
            _options.Database,
            uid,
            _options.Password,
            model,
            method,
            args
        };

        if (kwargs != null)
        {
            callArgs.Add(kwargs);
        }

        var payload = new
        {
            jsonrpc = "2.0",
            method = "call",
            params_ = new
            {
                service = "object",
                method = "execute_kw",
                args = callArgs.ToArray()
            },
            id = new Random().Next(100, 99999)
        };

        var json = JsonSerializer.Serialize(payload)
            .Replace("\"params_\":", "\"params\":");

        var response = await _httpClient.PostAsync("jsonrpc",
            new StringContent(json, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync();
        var node = JsonNode.Parse(content);

        if (node?["error"] != null)
        {
            _logger.LogError("Odoo returned error: {Error}", node["error"]?.ToJsonString());
            throw new InvalidOperationException($"Odoo error: {node["error"]?["message"]}");
        }

        return node?["result"];
    }

    public async Task<List<OdooProductDto>> GetProductsAsync()
    {
        try
        {
            var result = await CallExecuteKwAsync(
                "product.template",
                "search_read",
                new object[] { new object[] { new object[] { "sale_ok", "=", true } } },
                new
                {
                    fields = new[] { "id", "name", "list_price", "description", "categ_id", "qty_available", "image_1920" },
                    limit = 80
                });

            var products = new List<OdooProductDto>();
            if (result is JsonArray array)
            {
                foreach (var item in array)
                {
                    if (item == null) continue;

                    int id = item["id"]?.GetValue<int>() ?? 0;
                    string name = item["name"]?.GetValue<string>() ?? "Producto";
                    string? desc = item["description"] is JsonValue dv && dv.TryGetValue<string>(out var dStr) ? dStr : null;
                    decimal price = item["list_price"]?.GetValue<decimal>() ?? 0m;
                    
                    int stock = 50; // Demo stock default
                    if (item["qty_available"] is JsonValue qv && qv.TryGetValue<int>(out var qInt))
                    {
                        stock = Math.Max(stock, qInt);
                    }

                    int? catId = null;
                    string? catName = null;
                    if (item["categ_id"] is JsonArray catArr && catArr.Count >= 2)
                    {
                        catId = catArr[0]?.GetValue<int>();
                        catName = catArr[1]?.GetValue<string>();
                    }

                    bool hasImage = false;
                    if (item["image_1920"] is JsonValue imgVal && imgVal.TryGetValue<string>(out var imgB64))
                    {
                        hasImage = !string.IsNullOrWhiteSpace(imgB64);
                    }

                    products.Add(new OdooProductDto
                    {
                        Id = id,
                        Name = name,
                        Description = desc,
                        UnitPrice = price,
                        UnitsInStock = stock,
                        HasImage = hasImage,
                        ImageContentType = hasImage ? "image/png" : null,
                        CategoryId = catId,
                        CategoryName = catName
                    });
                }
            }

            return products;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting products from Odoo");
            return new List<OdooProductDto>();
        }
    }

    public async Task<OdooProductDto?> GetProductByIdAsync(int id)
    {
        var result = await CallExecuteKwAsync(
            "product.template",
            "search_read",
            new object[] { new object[] { new object[] { "id", "=", id } } },
            new
            {
                fields = new[] { "id", "name", "list_price", "description", "categ_id", "qty_available", "image_1920" }
            });

        if (result is JsonArray array && array.Count > 0)
        {
            var item = array[0];
            if (item == null) return null;

            int prodId = item["id"]?.GetValue<int>() ?? 0;
            string name = item["name"]?.GetValue<string>() ?? "Producto";
            string? desc = item["description"] is JsonValue dv && dv.TryGetValue<string>(out var dStr) ? dStr : null;
            decimal price = item["list_price"]?.GetValue<decimal>() ?? 0m;
            int stock = 50;
            if (item["qty_available"] is JsonValue qv && qv.TryGetValue<int>(out var qInt))
            {
                stock = Math.Max(stock, qInt);
            }

            int? catId = null;
            string? catName = null;
            if (item["categ_id"] is JsonArray catArr && catArr.Count >= 2)
            {
                catId = catArr[0]?.GetValue<int>();
                catName = catArr[1]?.GetValue<string>();
            }

            bool hasImage = false;
            if (item["image_1920"] is JsonValue imgVal && imgVal.TryGetValue<string>(out var imgB64))
            {
                hasImage = !string.IsNullOrWhiteSpace(imgB64);
            }

            return new OdooProductDto
            {
                Id = prodId,
                Name = name,
                Description = desc,
                UnitPrice = price,
                UnitsInStock = stock,
                HasImage = hasImage,
                ImageContentType = hasImage ? "image/png" : null,
                CategoryId = catId,
                CategoryName = catName
            };
        }

        return null;
    }

    public async Task<byte[]?> GetProductImageAsync(int id)
    {
        try
        {
            var result = await CallExecuteKwAsync(
                "product.template",
                "read",
                new object[] { new object[] { id } },
                new { fields = new[] { "image_1920" } });

            if (result is JsonArray array && array.Count > 0)
            {
                var imgProp = array[0]?["image_1920"];
                if (imgProp is JsonValue jv)
                {
                    try
                    {
                        var b64 = jv.GetValue<string?>();
                        if (!string.IsNullOrWhiteSpace(b64))
                        {
                            return Convert.FromBase64String(b64);
                        }
                    }
                    catch
                    {
                        // Odoo retorna false booleano cuando no hay imagen cargada
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer la imagen del producto {Id} desde Odoo", id);
        }

        return null;
    }

    public async Task<int> CreateProductAsync(string name, decimal unitPrice, string? description, int? categoryId, byte[]? imageData)
    {
        try
        {
            var vals = new Dictionary<string, object?>
            {
                ["name"] = name,
                ["list_price"] = unitPrice,
                ["description"] = description ?? "",
                ["sale_ok"] = true
            };
            if (categoryId.HasValue) vals["categ_id"] = categoryId.Value;
            if (imageData != null && imageData.Length > 0) vals["image_1920"] = Convert.ToBase64String(imageData);

            var result = await CallExecuteKwAsync(
                "product.template",
                "create",
                new object[] { vals });

            if (result is JsonValue val && val.TryGetValue<int>(out var newId))
            {
                return newId;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating product {Name} in Odoo", name);
        }
        return 0;
    }

    public async Task<bool> UpdateProductAsync(int id, string name, decimal unitPrice, string? description, int? categoryId, byte[]? imageData)
    {
        try
        {
            var vals = new Dictionary<string, object?>
            {
                ["name"] = name,
                ["list_price"] = unitPrice,
                ["description"] = description ?? ""
            };
            if (categoryId.HasValue) vals["categ_id"] = categoryId.Value;
            if (imageData != null && imageData.Length > 0) vals["image_1920"] = Convert.ToBase64String(imageData);

            var result = await CallExecuteKwAsync(
                "product.template",
                "write",
                new object[] { new object[] { id }, vals });

            return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating product {Id} in Odoo", id);
            return false;
        }
    }

    public async Task<bool> UpdateProductImageAsync(int id, byte[] imageData)
    {
        try
        {
            var vals = new Dictionary<string, object?>
            {
                ["image_1920"] = Convert.ToBase64String(imageData)
            };

            var result = await CallExecuteKwAsync(
                "product.template",
                "write",
                new object[] { new object[] { id }, vals });

            return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating product image {Id} in Odoo", id);
            return false;
        }
    }

    public async Task<bool> DeleteProductImageAsync(int id)
    {
        try
        {
            var vals = new Dictionary<string, object?>
            {
                ["image_1920"] = false
            };

            var result = await CallExecuteKwAsync(
                "product.template",
                "write",
                new object[] { new object[] { id }, vals });

            return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting product image {Id} in Odoo", id);
            return false;
        }
    }

    public async Task<bool> DeleteProductAsync(int id)
    {
        try
        {
            var result = await CallExecuteKwAsync(
                "product.template",
                "unlink",
                new object[] { new object[] { id } });

            return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting product {Id} from Odoo", id);
            return false;
        }
    }


    public async Task<List<OdooCategoryDto>> GetCategoriesAsync()
    {
        var result = await CallExecuteKwAsync(
            "product.category",
            "search_read",
            new object[] { new object[] { } },
            new { fields = new[] { "id", "name", "complete_name" }, limit = 50 });

        var categories = new List<OdooCategoryDto>();
        if (result is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item == null) continue;
                categories.Add(new OdooCategoryDto
                {
                    Id = item["id"]?.GetValue<int>() ?? 0,
                    Name = item["name"]?.GetValue<string>() ?? "",
                    CompleteName = item["complete_name"]?.GetValue<string>()
                });
            }
        }

        return categories;
    }

    private async Task<int> GetOrCreatePartnerAsync(string customerId, string? address, string? city, string? country)
    {
        // Si customerId es un ID numérico real de Odoo (res.partner), verificar directamente por id
        if (int.TryParse(customerId?.Trim(), out var numericId) && numericId > 0)
        {
            var byIdResult = await CallExecuteKwAsync(
                "res.partner",
                "search_read",
                new object[] { new object[] { new object[] { "id", "=", numericId } } },
                new { fields = new[] { "id" }, limit = 1 });

            if (byIdResult is JsonArray idArr && idArr.Count > 0)
            {
                return idArr[0]?["id"]?.GetValue<int>() ?? numericId;
            }
        }

        // Buscar por email o nombre
        var searchResult = await CallExecuteKwAsync(
            "res.partner",
            "search_read",
            new object[] {
                new object[] {
                    "|",
                    new object[] { "email", "=", customerId },
                    new object[] { "name", "=", customerId }
                }
            },
            new { fields = new[] { "id" }, limit = 1 });

        if (searchResult is JsonArray arr && arr.Count > 0)
        {
            return arr[0]?["id"]?.GetValue<int>() ?? 10;
        }

        // Crear partner nuevo si no existe
        var newPartner = new Dictionary<string, object?>
        {
            ["name"] = customerId.Contains("@") ? customerId.Split('@')[0] : customerId,
            ["email"] = customerId.Contains("@") ? customerId : $"{customerId}@northwind.com",
            ["street"] = address ?? "Local",
            ["city"] = city ?? "Quito"
        };

        var createResult = await CallExecuteKwAsync(
            "res.partner",
            "create",
            new object[] { newPartner });

        if (createResult is JsonValue val && val.TryGetValue<int>(out var newId))
        {
            return newId;
        }

        return 10; // Fallback partner
    }

    private async Task<int> ResolveProductVariantIdAsync(int templateOrProductId)
    {
        // Verificar si existe como product.product directo
        var checkVariant = await CallExecuteKwAsync(
            "product.product",
            "search_read",
            new object[] { new object[] { new object[] { "id", "=", templateOrProductId } } },
            new { fields = new[] { "id" }, limit = 1 });

        if (checkVariant is JsonArray vArr && vArr.Count > 0)
        {
            return templateOrProductId;
        }

        // Si fue un product.template ID, buscar su primer product.product asociado
        var findByTemplate = await CallExecuteKwAsync(
            "product.product",
            "search_read",
            new object[] { new object[] { new object[] { "product_tmpl_id", "=", templateOrProductId } } },
            new { fields = new[] { "id" }, limit = 1 });

        if (findByTemplate is JsonArray tArr && tArr.Count > 0)
        {
            return tArr[0]?["id"]?.GetValue<int>() ?? templateOrProductId;
        }

        return templateOrProductId;
    }

    public async Task<int> CreateOrderAsync(
        string customerId,
        string? shipAddress,
        string? shipCity,
        string? shipCountry,
        string? shipPostalCode,
        List<(int productId, int quantity, decimal unitPrice)> items)
    {
        if (items == null || items.Count == 0)
        {
            throw new ArgumentException("No se pueden crear pedidos sin artículos.");
        }

        int partnerId = await GetOrCreatePartnerAsync(customerId, shipAddress, shipCity, shipCountry);

        // resumen de cambio: consultar en odoo si el cliente esta bloqueado o ya fue desbloqueado
        var datosCliente = await CallExecuteKwAsync(
            "res.partner",
            "read",
            new object[] { new object[] { partnerId } },
            new { fields = new[] { "x_bloqueado_compra", "x_desbloqueado_admin" } });

        bool estaBloqueado = false;
        bool fueDesbloqueado = false;
        if (datosCliente is JsonArray clienteArr && clienteArr.Count > 0 && clienteArr[0] != null)
        {
            estaBloqueado = GetSafeBool(clienteArr[0]!["x_bloqueado_compra"]);
            fueDesbloqueado = GetSafeBool(clienteArr[0]!["x_desbloqueado_admin"]);
        }

        // si ya esta bloqueado en odoo, no dejar comprar
        if (estaBloqueado)
        {
            throw new InvalidOperationException("No se puede comprar: tu cuenta esta bloqueada. Debes desbloquearla desde Odoo.");
        }

        // contar cuantos productos diferentes tiene el carrito y calcular el total con iva 15%
        int productosDiferentes = items.Select(i => i.productId).Distinct().Count();
        bool sonProductosPares = productosDiferentes > 0 && productosDiferentes % 2 == 0;
        decimal subtotalOrden = items.Sum(i => i.unitPrice * i.quantity);
        decimal totalAPagar = Math.Round(subtotalOrden * 1.15m, 2);

        // si son productos pares diferentes, el total supera 100 y aun no ha sido desbloqueado en odoo -> bloquear una sola vez
        if (sonProductosPares && totalAPagar > 100m && !fueDesbloqueado)
        {
            await CallExecuteKwAsync(
                "res.partner",
                "write",
                new object[]
                {
                    new object[] { partnerId },
                    new Dictionary<string, object>
                    {
                        ["x_bloqueado_compra"] = true,
                        ["x_desbloqueado_admin"] = false
                    }
                });

            throw new InvalidOperationException(
                $"No se puede comprar: tu cuenta fue bloqueada automaticamente porque elegiste {productosDiferentes} productos diferentes (par) y el total a pagar (${totalAPagar:F2}) supera los $100. Desbloqueala en Odoo para poder comprar.");
        }

        var orderLines = new List<object>();
        foreach (var item in items)
        {
            int variantId = await ResolveProductVariantIdAsync(item.productId);

            var lineValues = new Dictionary<string, object>
            {
                ["product_id"] = variantId,
                ["product_uom_qty"] = item.quantity,
                ["price_unit"] = (double)item.unitPrice
            };

            // Estructura [0, 0, values] para crear líneas hijas en Odoo
            orderLines.Add(new object[] { 0, 0, lineValues });
        }

        var orderData = new Dictionary<string, object>
        {
            ["partner_id"] = partnerId,
            ["order_line"] = orderLines
        };

        var result = await CallExecuteKwAsync(
            "sale.order",
            "create",
            new object[] { orderData });

        if (result is JsonValue rVal && rVal.TryGetValue<int>(out var orderId))
        {
            _logger.LogInformation("Order created in Odoo successfully. ID: {OrderId}", orderId);
            try
            {
                await CallExecuteKwAsync(
                    "sale.order",
                    "action_confirm",
                    new object[] { new object[] { orderId } });
                _logger.LogInformation("Order {OrderId} confirmed in Odoo via action_confirm.", orderId);

                // 1. Marcar cantidades entregadas en las líneas de la orden
                var orderRead = await CallExecuteKwAsync(
                    "sale.order",
                    "read",
                    new object[] { new object[] { orderId } },
                    new { fields = new[] { "order_line" } });

                if (orderRead is JsonArray oArr && oArr.Count > 0 && oArr[0]?["order_line"] is JsonArray lineIds)
                {
                    foreach (var lIdVal in lineIds)
                    {
                        int lineId = lIdVal?.GetValue<int>() ?? 0;
                        if (lineId > 0)
                        {
                            var lineData = await CallExecuteKwAsync(
                                "sale.order.line",
                                "read",
                                new object[] { new object[] { lineId } },
                                new { fields = new[] { "product_uom_qty" } });
                            if (lineData is JsonArray ldArr && ldArr.Count > 0 && ldArr[0]?["product_uom_qty"] is JsonValue uomVal && uomVal.TryGetValue<double>(out var qty))
                            {
                                await CallExecuteKwAsync(
                                    "sale.order.line",
                                    "write",
                                    new object[] { new object[] { lineId }, new Dictionary<string, object> { ["qty_delivered"] = qty } });
                            }
                        }
                    }
                }

                // 2. Crear factura de cliente mediante el wizard oficial de Odoo
                var ctx = new Dictionary<string, object>
                {
                    ["active_ids"] = new object[] { orderId },
                    ["active_id"] = orderId,
                    ["active_model"] = "sale.order"
                };

                var wizRes = await CallExecuteKwAsync(
                    "sale.advance.payment.inv",
                    "create",
                    new object[] { new Dictionary<string, object> { ["advance_payment_method"] = "delivered" } },
                    new { context = ctx });

                if (wizRes is JsonValue wizVal && wizVal.TryGetValue<int>(out var wizId))
                {
                    await CallExecuteKwAsync(
                        "sale.advance.payment.inv",
                        "create_invoices",
                        new object[] { new object[] { wizId } },
                        new { context = ctx });
                }

                // 3. Publicar factura y registrar pago automático
                var orderInvs = await CallExecuteKwAsync(
                    "sale.order",
                    "read",
                    new object[] { new object[] { orderId } },
                    new { fields = new[] { "invoice_ids" } });

                if (orderInvs is JsonArray invArr && invArr.Count > 0 && invArr[0]?["invoice_ids"] is JsonArray invIds && invIds.Count > 0)
                {
                    var idList = invIds.Select(v => v?.GetValue<int>() ?? 0).Where(id => id > 0).ToList();
                    if (idList.Count > 0)
                    {
                        await CallExecuteKwAsync(
                            "account.move",
                            "action_post",
                            new object[] { idList.Cast<object>().ToArray() });

                        foreach (var invId in idList)
                        {
                            try
                            {
                                var payCtx = new Dictionary<string, object>
                                {
                                    ["active_ids"] = new object[] { invId },
                                    ["active_model"] = "account.move"
                                };
                                var payWizRes = await CallExecuteKwAsync(
                                    "account.payment.register",
                                    "create",
                                    new object[] { new Dictionary<string, object>() },
                                    new { context = payCtx });

                                if (payWizRes is JsonValue pwVal && pwVal.TryGetValue<int>(out var pwId))
                                {
                                    await CallExecuteKwAsync(
                                        "account.payment.register",
                                        "action_create_payments",
                                        new object[] { new object[] { pwId } },
                                        new { context = payCtx });
                                }
                            }
                            catch (Exception pEx)
                            {
                                _logger.LogWarning(pEx, "No se pudo autoregistrar el pago para la factura {InvId}", invId);
                            }
                        }
                    }
                }
            }
            catch (Exception confirmEx)
            {
                _logger.LogWarning(confirmEx, "Error durante la confirmación/facturación automática de la orden {OrderId} en Odoo.", orderId);
            }
            return orderId;
        }

        throw new InvalidOperationException("No se pudo obtener el identificador de orden generado por Odoo.");
    }

    public async Task<List<OdooOrderDto>> GetAllOrdersAsync()
    {
        var result = await CallExecuteKwAsync(
            "sale.order",
            "search_read",
            new object[] { new object[] { } },
            new
            {
                fields = new[] { "id", "name", "partner_id", "amount_total", "date_order", "state", "order_line" },
                limit = 50,
                order = "id desc"
            });

        return await MapOrdersFromJsonArrayAsync(result as JsonArray);
    }

    public async Task<List<OdooOrderDto>> GetOrdersByCustomerAsync(string customerId)
    {
        int partnerId = await GetOrCreatePartnerAsync(customerId, null, null, null);

        var result = await CallExecuteKwAsync(
            "sale.order",
            "search_read",
            new object[] { new object[] { new object[] { "partner_id", "=", partnerId } } },
            new
            {
                fields = new[] { "id", "name", "partner_id", "amount_total", "date_order", "state", "order_line" },
                limit = 50,
                order = "id desc"
            });

        return await MapOrdersFromJsonArrayAsync(result as JsonArray);
    }

    public async Task<OdooOrderDto?> GetOrderByIdAsync(int orderId)
    {
        var result = await CallExecuteKwAsync(
            "sale.order",
            "read",
            new object[] { new object[] { orderId } },
            new
            {
                fields = new[] { "id", "name", "partner_id", "amount_total", "date_order", "state", "order_line" }
            });

        if (result is JsonArray arr && arr.Count > 0)
        {
            var list = await MapOrdersFromJsonArrayAsync(arr);
            return list.FirstOrDefault();
        }

        return null;
    }

    private async Task<List<OdooOrderDto>> MapOrdersFromJsonArrayAsync(JsonArray? ordersArray)
    {
        var orders = new List<OdooOrderDto>();
        if (ordersArray == null) return orders;

        // Recolectar todos los order_line IDs
        var allLineIds = new List<int>();
        foreach (var o in ordersArray)
        {
            if (o?["order_line"] is JsonArray linesArr)
            {
                foreach (var lId in linesArr)
                {
                    if (lId != null && lId.GetValue<int>() is int idInt)
                    {
                        allLineIds.Add(idInt);
                    }
                }
            }
        }

        // Consultar los detalles de las líneas en Odoo
        var linesMap = new Dictionary<int, JsonNode>();
        if (allLineIds.Count > 0)
        {
            var linesResult = await CallExecuteKwAsync(
                "sale.order.line",
                "read",
                new object[] { allLineIds.Distinct().ToArray() },
                new { fields = new[] { "id", "order_id", "product_id", "price_unit", "product_uom_qty" } });

            if (linesResult is JsonArray lArr)
            {
                foreach (var lNode in lArr)
                {
                    if (lNode != null && lNode["id"]?.GetValue<int>() is int lId)
                    {
                        linesMap[lId] = lNode;
                    }
                }
            }
        }

        foreach (var item in ordersArray)
        {
            if (item == null) continue;

            int id = item["id"]?.GetValue<int>() ?? 0;
            string name = item["name"]?.GetValue<string>() ?? $"Order-{id}";
            decimal total = item["amount_total"]?.GetValue<decimal>() ?? 0m;
            string state = item["state"]?.GetValue<string>() ?? "draft";
            DateTime date = DateTime.TryParse(item["date_order"]?.GetValue<string>(), out var dt) ? dt : DateTime.UtcNow;

            string custName = "Cliente";
            if (item["partner_id"] is JsonArray pArr && pArr.Count >= 2)
            {
                custName = pArr[1]?.GetValue<string>() ?? custName;
            }

            var details = new List<OdooOrderDetailDto>();
            if (item["order_line"] is JsonArray linesArr)
            {
                foreach (var lIdNode in linesArr)
                {
                    if (lIdNode != null && lIdNode.GetValue<int>() is int lineId && linesMap.TryGetValue(lineId, out var lineData))
                    {
                        int prodId = 0;
                        string prodName = "Producto";
                        if (lineData["product_id"] is JsonArray prArr && prArr.Count >= 2)
                        {
                            prodId = prArr[0]?.GetValue<int>() ?? 0;
                            prodName = prArr[1]?.GetValue<string>() ?? prodName;
                        }

                        decimal unitPrice = lineData["price_unit"]?.GetValue<decimal>() ?? 0m;
                        int qty = (int)(lineData["product_uom_qty"]?.GetValue<double>() ?? 1.0);

                        details.Add(new OdooOrderDetailDto
                        {
                            OrderId = id,
                            ProductId = prodId,
                            ProductName = prodName,
                            UnitPrice = unitPrice,
                            Quantity = qty
                        });
                    }
                }
            }

            orders.Add(new OdooOrderDto
            {
                Id = id,
                Name = name,
                CustomerId = custName,
                CustomerName = custName,
                AmountTotal = total,
                State = state,
                OrderDate = date,
                OrderDetails = details
            });
        }

        return orders;
    }

    public async Task<List<OdooCustomerDto>> GetCustomersAsync()
    {
        try
        {
            var result = await CallExecuteKwAsync(
                "res.partner",
                "search_read",
                new object[] { new object[] { } },
                new
                {
                    fields = new[] { "id", "name", "email", "phone", "city", "street", "zip", "vat", "country_id", "credit", "parent_id", "x_bloqueado_compra" },
                    limit = 1000,
                    order = "id desc"
                });

            var customers = new List<OdooCustomerDto>();
            if (result is JsonArray array)
            {
                foreach (var item in array)
                {
                    if (item == null) continue;
                    var c = MapJsonToCustomer(item);
                    if (c != null) customers.Add(c);
                }
            }
            return customers;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo clientes desde Odoo");
            return new List<OdooCustomerDto>();
        }
    }

    public async Task<OdooCustomerDto?> GetCustomerByIdAsync(string id)
    {
        try
        {
            object[] domain;
            if (int.TryParse(id, out int intId))
            {
                domain = new object[] { new object[] { "id", "=", intId } };
            }
            else
            {
                domain = new object[]
                {
                    "|",
                    new object[] { "email", "=", id },
                    new object[] { "vat", "=", id }
                };
            }

            var result = await CallExecuteKwAsync(
                "res.partner",
                "search_read",
                new object[] { domain },
                new
                {
                    fields = new[] { "id", "name", "email", "phone", "city", "street", "zip", "vat", "country_id", "credit", "parent_id", "x_bloqueado_compra" },
                    limit = 1
                });

            if (result is JsonArray array && array.Count > 0 && array[0] != null)
            {
                return MapJsonToCustomer(array[0]!);
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error buscando cliente {Id} en Odoo", id);
            return null;
        }
    }

    public async Task<OdooCustomerDto?> GetCustomerByEmailAsync(string email)
    {
        try
        {
            var result = await CallExecuteKwAsync(
                "res.partner",
                "search_read",
                new object[] { new object[] { new object[] { "email", "=", email } } },
                new
                {
                    fields = new[] { "id", "name", "email", "phone", "city", "street", "zip", "vat", "country_id", "credit", "parent_id", "x_bloqueado_compra" },
                    limit = 1
                });

            if (result is JsonArray array && array.Count > 0 && array[0] != null)
            {
                return MapJsonToCustomer(array[0]!);
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error buscando cliente por email {Email} en Odoo", email);
            return null;
        }
    }

    public async Task<byte[]?> GetCustomerProfilePictureAsync(string id)
    {
        try
        {
            int partnerId = 0;
            if (!int.TryParse(id, out partnerId))
            {
                var cust = await GetCustomerByIdAsync(id);
                if (cust == null || !int.TryParse(cust.Id, out partnerId)) return null;
            }

            var result = await CallExecuteKwAsync(
                "res.partner",
                "read",
                new object[] { new object[] { partnerId } },
                new { fields = new[] { "image_1920" } });

            if (result is JsonArray array && array.Count > 0 && array[0] != null)
            {
                if (array[0]!["image_1920"] is JsonValue val && val.TryGetValue<string>(out var b64) && !string.IsNullOrWhiteSpace(b64))
                {
                    return Convert.FromBase64String(b64);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer la foto del cliente {Id} desde Odoo", id);
        }
        return null;
    }

    public async Task<string> CreateCustomerAsync(string firstName, string lastName, string email, string? phone, string? city, string? cedula, string? address)
    {
        var fullName = $"{firstName} {lastName}".Trim();
        var vals = new Dictionary<string, object?>
        {
            ["name"] = string.IsNullOrWhiteSpace(fullName) ? email : fullName,
            ["email"] = email,
            ["phone"] = phone ?? "",
            ["city"] = city ?? "Ambato",
            ["street"] = address ?? "",
            ["vat"] = cedula ?? ""
        };

        var result = await CallExecuteKwAsync(
            "res.partner",
            "create",
            new object[] { vals });

        if (result is JsonValue val && val.TryGetValue<int>(out var newId))
        {
            return newId.ToString();
        }
        return "0";
    }

    public async Task<bool> UpdateCustomerAsync(string id, string? firstName, string? lastName, string? email, string? phone, string? city, string? address)
    {
        if (!int.TryParse(id, out int partnerId))
        {
            var cust = await GetCustomerByIdAsync(id);
            if (cust == null || !int.TryParse(cust.Id, out partnerId)) return false;
        }

        var vals = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(firstName) || !string.IsNullOrWhiteSpace(lastName))
        {
            vals["name"] = $"{firstName} {lastName}".Trim();
        }
        if (!string.IsNullOrWhiteSpace(email)) vals["email"] = email;
        if (phone != null) vals["phone"] = phone;
        if (city != null) vals["city"] = city;
        if (address != null) vals["street"] = address;

        var result = await CallExecuteKwAsync(
            "res.partner",
            "write",
            new object[] { new object[] { partnerId }, vals });

        return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
    }

    public async Task<bool> UpdateCustomerProfilePictureAsync(string id, byte[] imageData)
    {
        if (!int.TryParse(id, out int partnerId))
        {
            var cust = await GetCustomerByIdAsync(id);
            if (cust == null || !int.TryParse(cust.Id, out partnerId)) return false;
        }

        var vals = new Dictionary<string, object?>
        {
            ["image_1920"] = Convert.ToBase64String(imageData)
        };

        var result = await CallExecuteKwAsync(
            "res.partner",
            "write",
            new object[] { new object[] { partnerId }, vals });

        return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
    }

    public async Task<bool> DeleteCustomerAsync(string id)
    {
        if (!int.TryParse(id, out int partnerId))
        {
            var cust = await GetCustomerByIdAsync(id);
            if (cust == null || !int.TryParse(cust.Id, out partnerId)) return false;
        }

        var result = await CallExecuteKwAsync(
            "res.partner",
            "unlink",
            new object[] { new object[] { partnerId } });

        return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
    }

    public async Task<bool> DeleteCustomerProfilePictureAsync(string id)
    {
        if (!int.TryParse(id, out int partnerId))
        {
            var cust = await GetCustomerByIdAsync(id);
            if (cust == null || !int.TryParse(cust.Id, out partnerId)) return false;
        }

        var vals = new Dictionary<string, object?>
        {
            ["image_1920"] = false
        };

        var result = await CallExecuteKwAsync(
            "res.partner",
            "write",
            new object[] { new object[] { partnerId }, vals });

        return result is JsonValue bv && bv.TryGetValue<bool>(out var ok) && ok;
    }

    private static string GetSafeString(JsonNode? node, string fallback = "")
    {
        if (node is JsonValue val && val.TryGetValue<string>(out var str))
        {
            return str ?? fallback;
        }
        return fallback;
    }

    private static decimal GetSafeDecimal(JsonNode? node, decimal fallback = 0m)
    {
        if (node is JsonValue val)
        {
            if (val.TryGetValue<decimal>(out var d)) return d;
            if (val.TryGetValue<double>(out var db)) return (decimal)db;
        }
        return fallback;
    }

    // resumen de cambio: helper para leer campos booleanos desde odoo
    private static bool GetSafeBool(JsonNode? node, bool fallback = false)
    {
        if (node is JsonValue val && val.TryGetValue<bool>(out var b))
        {
            return b;
        }
        return fallback;
    }

    private static OdooCustomerDto? MapJsonToCustomer(JsonNode item)
    {
        int pId = item["id"]?.GetValue<int>() ?? 0;
        if (pId <= 0) return null;

        string name = GetSafeString(item["name"], "Cliente");
        string email = GetSafeString(item["email"], "");
        string phone = GetSafeString(item["phone"], "");
        string city = GetSafeString(item["city"], "Ambato");
        string street = GetSafeString(item["street"], "");
        string zip = GetSafeString(item["zip"], "");
        string vat = GetSafeString(item["vat"], $"180{pId.ToString().PadLeft(7, '0')}");
        
        string country = "Ecuador";
        if (item["country_id"] is JsonArray ca && ca.Count >= 2)
        {
            country = GetSafeString(ca[1], "Ecuador");
        }

        decimal credit = GetSafeDecimal(item["credit"], 0m);

        var parts = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string firstName = parts.Length > 0 ? parts[0] : name;
        string lastName = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";

        return new OdooCustomerDto
        {
            Id = pId.ToString(),
            Cedula = vat,
            FirstName = firstName,
            LastName = lastName,
            CompanyName = name,
            Email = email,
            Phone = phone,
            City = city,
            Country = country,
            Address = street,
            PostalCode = zip,
            CurrentBalance = credit,
            HasImage = true,
            ProfilePictureContentType = "image/png",
            // resumen de cambio: devolver estado de bloqueo al celular
            BloqueadoCompra = GetSafeBool(item["x_bloqueado_compra"])
        };
    }
}
