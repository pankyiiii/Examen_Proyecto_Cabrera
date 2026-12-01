package uta.edu.ec.proyecto_final_moviles.data.repository

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import uta.edu.ec.proyecto_final_moviles.api.ApiClient
import uta.edu.ec.proyecto_final_moviles.api.NorthwindApi
import uta.edu.ec.proyecto_final_moviles.data.mapper.OrderMapper
import uta.edu.ec.proyecto_final_moviles.domain.model.OrderDomain
import uta.edu.ec.proyecto_final_moviles.domain.repository.IOrderRepository
import uta.edu.ec.proyecto_final_moviles.domain.repository.OrderItemParam
import uta.edu.ec.proyecto_final_moviles.models.CreateOrderDetailRequest
import uta.edu.ec.proyecto_final_moviles.models.CreateOrderRequest

class OrderRepositoryImpl(
    private val api: NorthwindApi = ApiClient.apiService
) : IOrderRepository {

    override suspend fun createOrder(
        customerId: String,
        shipAddress: String,
        shipCity: String,
        shipCountry: String,
        shipPostalCode: String,
        items: List<OrderItemParam>
    ): Result<Int> = withContext(Dispatchers.IO) {
        try {
            val request = CreateOrderRequest(
                customerId = customerId,
                shipAddress = shipAddress,
                shipCity = shipCity,
                shipCountry = shipCountry,
                shipPostalCode = shipPostalCode,
                orderDetails = items.map {
                    CreateOrderDetailRequest(it.productId, it.unitPrice, it.quantity)
                }
            )
            val response = api.createOrder(request).execute()
            if (response.isSuccessful) {
                val rawBody = response.body()?.string() ?: ""
                var orderId = 0
                try {
                    val json = JSONObject(rawBody)
                    orderId = json.optInt("id", json.optInt("orderId", 1))
                } catch (e: Exception) {
                    orderId = rawBody.trim().toIntOrNull() ?: 1
                }
                Result.success(orderId)
            } else {
                // resumen de cambio: sacar el texto limpio del error cuando la api bloquea la compra
                val errorBody = response.errorBody()?.string() ?: "Error HTTP ${response.code()}"
                val mensajeError = try {
                    val jsonError = JSONObject(errorBody)
                    jsonError.optString("error", jsonError.optString("detail", errorBody))
                } catch (e: Exception) {
                    errorBody
                }
                Result.failure(Exception(mensajeError))
            }
        } catch (e: Exception) {
            Result.failure(e)
        }
    }

    override suspend fun getCustomerOrders(customerId: String): Result<List<OrderDomain>> = withContext(Dispatchers.IO) {
        try {
            val response = api.getOrdersByCustomer(customerId).execute()
            if (response.isSuccessful && response.body() != null) {
                Result.success(OrderMapper.toDomainList(response.body()!!))
            } else {
                Result.failure(Exception("Error al cargar historial (HTTP ${response.code()})"))
            }
        } catch (e: Exception) {
            Result.failure(e)
        }
    }
}
