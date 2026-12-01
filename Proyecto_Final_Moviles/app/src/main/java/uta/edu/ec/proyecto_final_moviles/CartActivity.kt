package uta.edu.ec.proyecto_final_moviles

import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.ProgressBar
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.bottomnavigation.BottomNavigationView
import androidx.lifecycle.ViewModelProvider
import retrofit2.Call
import retrofit2.Callback
import retrofit2.Response
import uta.edu.ec.proyecto_final_moviles.api.ApiClient
import uta.edu.ec.proyecto_final_moviles.data.mapper.ProductMapper
import uta.edu.ec.proyecto_final_moviles.models.CartManager
import uta.edu.ec.proyecto_final_moviles.models.CreateOrderDetailRequest
import uta.edu.ec.proyecto_final_moviles.models.CreateOrderRequest
import uta.edu.ec.proyecto_final_moviles.presentation.state.UiState
import uta.edu.ec.proyecto_final_moviles.presentation.viewmodel.CartViewModel
import uta.edu.ec.proyecto_final_moviles.presentation.viewmodel.ProductViewModel
import uta.edu.ec.proyecto_final_moviles.presentation.viewmodel.ViewModelFactory

class CartActivity : AppCompatActivity() {

    private lateinit var cartViewModel: CartViewModel
    private lateinit var productViewModel: ProductViewModel

    private lateinit var rvCartItems: RecyclerView
    private lateinit var tvEmptyCart: TextView
    private lateinit var tvSubtotal: TextView
    private lateinit var tvIva: TextView
    private lateinit var tvTotal: TextView
    private lateinit var btnCheckout: Button
    private lateinit var pbCart: ProgressBar
    private lateinit var bottomNavigation: BottomNavigationView
    private lateinit var adapter: CartAdapter
    private lateinit var tvWelcomeName: TextView
    private lateinit var ivCartProfilePic: com.google.android.material.imageview.ShapeableImageView
    private lateinit var btnCartLogout: com.google.android.material.button.MaterialButton
    private lateinit var etCartAddress: EditText
    private lateinit var etCartPostalCode: EditText

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_cart)

        // Ocultar barra de estado y navegación (Efecto inmersivo)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        WindowInsetsControllerCompat(window, window.decorView).let { controller ->
            controller.hide(WindowInsetsCompat.Type.systemBars())
            controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }
        supportActionBar?.hide()

        rvCartItems = findViewById(R.id.rvCartItems)
        tvEmptyCart = findViewById(R.id.tvEmptyCart)
        tvSubtotal = findViewById(R.id.tvSubtotal)
        tvIva = findViewById(R.id.tvIva)
        tvTotal = findViewById(R.id.tvTotal)
        btnCheckout = findViewById(R.id.btnCheckout)
        pbCart = findViewById(R.id.pbCart)
        bottomNavigation = findViewById(R.id.bottomNavigation)
        val cardBottomNav = findViewById<com.google.android.material.card.MaterialCardView>(R.id.cardBottomNav)
        
        ViewCompat.setOnApplyWindowInsetsListener(window.decorView.rootView) { _, insets ->
            val imeVisible = insets.isVisible(WindowInsetsCompat.Type.ime())
            cardBottomNav.visibility = if (imeVisible) View.GONE else View.VISIBLE
            insets
        }
        
        tvWelcomeName = findViewById(R.id.tvWelcomeName)
        ivCartProfilePic = findViewById(R.id.ivCartProfilePic)
        btnCartLogout = findViewById(R.id.btnCartLogout)
        etCartAddress = findViewById(R.id.etCartAddress)
        etCartPostalCode = findViewById(R.id.etCartPostalCode)

        val strictFilter = android.text.InputFilter { source, start, end, _, _, _ ->
            for (i in start until end) {
                val type = Character.getType(source[i].code)
                if (type == Character.SURROGATE.toInt() || type == Character.OTHER_SYMBOL.toInt()) return@InputFilter ""
            }
            null
        }
        val addressFilter = android.text.InputFilter { source, start, end, dest, dstart, dend ->
            val allowedChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789áéíóúÁÉÍÓÚñÑ .,-#/"
            for (i in start until end) {
                if (!allowedChars.contains(source[i])) return@InputFilter ""
            }
            null
        }
        val digitsOnly = android.text.InputFilter { source, start, end, _, _, _ ->
            for (i in start until end) if (!source[i].isDigit()) return@InputFilter ""
            null
        }
        etCartAddress.filters = arrayOf(strictFilter, addressFilter, android.text.InputFilter.LengthFilter(60))
        etCartPostalCode.filters = arrayOf(strictFilter, digitsOnly, android.text.InputFilter.LengthFilter(6))

        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        
        etCartAddress.setText(prefs.getString("user_address", ""))
        etCartPostalCode.setText(prefs.getString("user_postal_code", ""))
        
        val userName = prefs.getString("user_name", "Usuario")
        tvWelcomeName.text = userName
        
        val userId = prefs.getString("user_id", null)
        if (userId != null) {
            val imageUrl = "${uta.edu.ec.proyecto_final_moviles.api.ApiClient.BASE_URL}api/customers/${userId}/profile-picture"
            val builder = com.bumptech.glide.load.model.LazyHeaders.Builder()
            uta.edu.ec.proyecto_final_moviles.api.ApiClient.authToken?.let { builder.addHeader("Authorization", "Bearer $it") }
            val glideUrl = com.bumptech.glide.load.model.GlideUrl(imageUrl, builder.build())
            
            com.bumptech.glide.Glide.with(this)
                .load(glideUrl)
                .placeholder(R.drawable.bg_welcome)
                .error(R.drawable.bg_welcome)
                .into(ivCartProfilePic)
        }

        btnCartLogout.setOnClickListener {
            val dialog = android.app.Dialog(this)
            val view = layoutInflater.inflate(R.layout.dialog_logout, null)
            dialog.setContentView(view)
            dialog.window?.setBackgroundDrawable(android.graphics.drawable.ColorDrawable(android.graphics.Color.TRANSPARENT))
            val width = (resources.displayMetrics.widthPixels * 0.85).toInt()
            dialog.window?.setLayout(width, android.view.ViewGroup.LayoutParams.WRAP_CONTENT)
            view.findViewById<View>(R.id.btnCancelLogout).setOnClickListener { dialog.dismiss() }
            view.findViewById<View>(R.id.btnConfirmLogout).setOnClickListener {
                dialog.dismiss()
                prefs.edit().clear().apply()
                val intent = Intent(this, MainActivity::class.java)
                intent.flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TASK
                startActivity(intent)
                finish()
            }
            dialog.show()
        }

        bottomNavigation.selectedItemId = R.id.nav_cart
        bottomNavigation.setOnItemSelectedListener { item ->
            when (item.itemId) {
                R.id.nav_home -> {
                    startActivity(Intent(this, HomeActivity::class.java))
                    finish()
                    true
                }
                R.id.nav_cart -> true
                R.id.nav_history -> {
                    val intent = Intent(this@CartActivity, HistoryActivity::class.java)
                    startActivity(intent)
                    finish()
                    true
                }
                R.id.nav_profile -> {
                    startActivity(Intent(this, ProfileActivity::class.java))
                    finish()
                    true
                }
                else -> false
            }
        }

        cartViewModel = ViewModelProvider(this, ViewModelFactory())[CartViewModel::class.java]
        productViewModel = ViewModelProvider(this, ViewModelFactory())[ProductViewModel::class.java]
        setupCartObservers()

        setupRecyclerView()
        updateTotals()

        btnCheckout.setOnClickListener {
            if (CartManager.items.isEmpty()) {
                Toast.makeText(this, "El carrito está vacío", Toast.LENGTH_SHORT).show()
            } else {
                procesarCompra()
            }
        }
    }

    private fun setupCartObservers() {
        cartViewModel.totals.observe(this) { totals ->
            if (totals.itemCount == 0) {
                tvEmptyCart.visibility = View.VISIBLE
                rvCartItems.visibility = View.GONE
                findViewById<View>(R.id.shippingDataCard).visibility = View.GONE
                findViewById<View>(R.id.bottomSummary).visibility = View.GONE
            } else {
                tvEmptyCart.visibility = View.GONE
                rvCartItems.visibility = View.VISIBLE
                findViewById<View>(R.id.shippingDataCard).visibility = View.VISIBLE
                findViewById<View>(R.id.bottomSummary).visibility = View.VISIBLE
            }

            tvSubtotal.text = "$${String.format("%.2f", totals.subtotal)}"
            tvIva.text = "$${String.format("%.2f", totals.iva)}"
            tvTotal.text = "$${String.format("%.2f", totals.total)}"
        }

        cartViewModel.operationMessage.observe(this) { msg ->
            msg?.let {
                Toast.makeText(this, it, Toast.LENGTH_SHORT).show()
                cartViewModel.clearMessage()
            }
        }
    }

    private fun setupRecyclerView() {
        rvCartItems.layoutManager = LinearLayoutManager(this)
        adapter = CartAdapter(
            cartItems = CartManager.items,
            onQuantityChange = { item, newQuantity ->
                cartViewModel.updateQuantity(item.product.id, newQuantity)
                adapter.updateData(CartManager.items)
            },
            onRemoveItem = { item ->
                cartViewModel.removeProduct(item.product.id)
                adapter.updateData(CartManager.items)
            }
        )
        rvCartItems.adapter = adapter
    }

    private fun updateTotals() {
        cartViewModel.refresh()
    }

    private fun procesarCompra() {
        pbCart.visibility = View.VISIBLE
        btnCheckout.isEnabled = false

        productViewModel.productsState.observe(this) { state ->
            when (state) {
                is UiState.Success -> {
                    val serverProducts = state.data.map { ProductMapper.toDto(it) }
                    var valid = true
                    var errorMsg = ""

                    for (item in CartManager.items.toList()) {
                        val productServer = serverProducts.find { it.id == item.product.id }
                        if (productServer == null) {
                            valid = false
                            errorMsg = "Ups! El producto '${item.product.name}' ya no existe en la tienda."
                            cartViewModel.removeProduct(item.product.id)
                            break
                        } else if (productServer.unitsInStock < item.quantity) {
                            valid = false
                            errorMsg = "Ups! Solo quedan ${productServer.unitsInStock} unidades de '${item.product.name}'."
                            if (productServer.unitsInStock > 0) {
                                cartViewModel.updateQuantity(item.product.id, productServer.unitsInStock)
                            } else {
                                cartViewModel.removeProduct(item.product.id)
                            }
                            break
                        }
                    }

                    if (!valid) {
                        pbCart.visibility = View.GONE
                        btnCheckout.isEnabled = true
                        adapter.updateData(CartManager.items)
                        cartViewModel.refresh()
                        Toast.makeText(this@CartActivity, errorMsg, Toast.LENGTH_LONG).show()
                    } else {
                        validarClienteYEnviarOrden()
                    }
                }
                is UiState.Error -> {
                    pbCart.visibility = View.GONE
                    btnCheckout.isEnabled = true
                    Toast.makeText(this@CartActivity, "Error al validar disponibilidad: ${state.message}", Toast.LENGTH_SHORT).show()
                }
                else -> {}
            }
        }
        productViewModel.loadProducts()
    }

    private fun validarClienteYEnviarOrden() {
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        val userEmail = prefs.getString("user_email", "")?.trim() ?: ""
        val userId = prefs.getString("user_id", "")?.trim() ?: ""
        val userName = prefs.getString("user_name", "")?.trim() ?: ""

        // Buscamos siempre al cliente para obtener el CurrentBalance fresco
        ApiClient.apiService.getAllCustomers().enqueue(object : Callback<List<uta.edu.ec.proyecto_final_moviles.models.CustomerProfile>> {
            override fun onResponse(call: Call<List<uta.edu.ec.proyecto_final_moviles.models.CustomerProfile>>, response: Response<List<uta.edu.ec.proyecto_final_moviles.models.CustomerProfile>>) {
                if (response.isSuccessful && !response.body().isNullOrEmpty()) {
                    val list = response.body()!!
                    val customer = list.find { it.email.trim().equals(userEmail, ignoreCase = true) }
                        ?: (if (userId.isNotEmpty()) list.find { it.id.trim().equals(userId, ignoreCase = true) } else null)
                        ?: (if (userName.isNotEmpty()) list.find { "${it.firstName} ${it.lastName}".trim().equals(userName.trim(), ignoreCase = true) } else null)
                        ?: (if (userName.isNotEmpty()) list.find { "${it.firstName} ${it.lastName}".contains(userName, ignoreCase = true) } else null)

                    if (customer != null) {
                        prefs.edit().putString("user_id", customer.id).apply()
                        mostrarOpcionesDePago(customer)
                    } else {
                        pbCart.visibility = View.GONE
                        btnCheckout.isEnabled = true
                        Toast.makeText(this@CartActivity, "Error: No se encontró el perfil del cliente.", Toast.LENGTH_LONG).show()
                    }
                } else {
                    pbCart.visibility = View.GONE
                    btnCheckout.isEnabled = true
                    Toast.makeText(this@CartActivity, "Error al buscar cliente en el servidor.", Toast.LENGTH_SHORT).show()
                }
            }

            override fun onFailure(call: Call<List<uta.edu.ec.proyecto_final_moviles.models.CustomerProfile>>, t: Throwable) {
                pbCart.visibility = View.GONE
                btnCheckout.isEnabled = true
                Toast.makeText(this@CartActivity, "Error de red: ${t.message}", Toast.LENGTH_LONG).show()
            }
        })
    }

    private fun mostrarOpcionesDePago(customer: uta.edu.ec.proyecto_final_moviles.models.CustomerProfile) {
        pbCart.visibility = android.view.View.GONE
        btnCheckout.isEnabled = true

        // resumen de cambio: si el cliente ya esta bloqueado en odoo, impedir avanzar al pago
        if (customer.bloqueadoCompra) {
            val mensajeBloqueo = "No se puede comprar: tu cuenta esta bloqueada. Debes desbloquearla desde Odoo para poder comprar."
            Toast.makeText(this, mensajeBloqueo, Toast.LENGTH_LONG).show()
            val tituloRojo = android.text.SpannableString("No se puede comprar").apply {
                setSpan(android.text.style.ForegroundColorSpan(android.graphics.Color.parseColor("#DC2626")), 0, length, 0)
                setSpan(android.text.style.StyleSpan(android.graphics.Typeface.BOLD), 0, length, 0)
            }
            com.google.android.material.dialog.MaterialAlertDialogBuilder(this)
                .setTitle(tituloRojo)
                .setMessage(mensajeBloqueo)
                .setPositiveButton("Entendido") { dialog, _ -> dialog.dismiss() }
                .show()
            return
        }

        val totalApagar = CartManager.getTotal()
        val shipAddress = etCartAddress.text.toString().trim()
        var shipPostalCode = etCartPostalCode.text.toString().trim()

        if (shipAddress.isEmpty() || shipAddress.length < 5) {
            Toast.makeText(this, "Por favor ingrese una dirección válida (mínimo 5 caracteres)", Toast.LENGTH_SHORT).show()
            return
        }
        if (shipPostalCode.isEmpty()) {
            shipPostalCode = "180101"
            etCartPostalCode.setText(shipPostalCode)
        } else if (shipPostalCode.length != 6 || !shipPostalCode.all { it.isDigit() }) {
            Toast.makeText(this, "El código postal debe tener exactamente 6 dígitos numéricos (ej: 180101)", Toast.LENGTH_SHORT).show()
            return
        }

        // Guardar dirección en prefs para que PaymentDetailsActivity la use
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        prefs.edit().apply {
            putString("user_address", shipAddress)
            putString("user_postal_code", shipPostalCode)
        }.apply()

        // Lanzar el flujo de pago estilo Flutter
        val intent = Intent(this, PaymentMethodActivity::class.java).apply {
            putExtra(PaymentMethodActivity.EXTRA_CUSTOMER_ID, customer.id)
            putExtra(PaymentMethodActivity.EXTRA_WALLET_BALANCE, customer.currentBalance)
            putExtra(PaymentMethodActivity.EXTRA_TOTAL, totalApagar)
        }
        startActivity(intent)
    }

    private fun enviarOrden(customerId: String) {
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        val shipCity = prefs.getString("user_city", "Quito") ?: "Quito"
        val shipCountry = prefs.getString("user_country", "Ecuador") ?: "Ecuador"
        
        val shipAddress = etCartAddress.text.toString().trim()
        val shipPostalCode = etCartPostalCode.text.toString().trim()

        if (shipAddress.isEmpty() || shipPostalCode.isEmpty()) {
            pbCart.visibility = View.GONE
            btnCheckout.isEnabled = true
            Toast.makeText(this, "Por favor ingrese Ciudad/Dirección y Código Postal", Toast.LENGTH_SHORT).show()
            return
        }

        prefs.edit().apply {
            putString("user_address", shipAddress)
            putString("user_postal_code", shipPostalCode)
        }.apply()

        val orderDetails = CartManager.items.map {
            CreateOrderDetailRequest(
                productId = it.product.id,
                unitPrice = it.product.unitPrice,
                quantity = it.quantity
            )
        }

        val request = CreateOrderRequest(
            customerId = customerId,
            shipAddress = shipAddress.ifEmpty { "N/A" },
            shipCity = shipCity.ifEmpty { "N/A" },
            shipCountry = shipCountry.ifEmpty { "Ecuador" },
            shipPostalCode = shipPostalCode.ifEmpty { "000000" },
            orderDetails = orderDetails
        )

        pbCart.visibility = View.VISIBLE
        btnCheckout.isEnabled = false

        ApiClient.apiService.createOrder(request).enqueue(object : Callback<okhttp3.ResponseBody> {
            override fun onResponse(call: Call<okhttp3.ResponseBody>, response: Response<okhttp3.ResponseBody>) {
                pbCart.visibility = View.GONE
                btnCheckout.isEnabled = true

                if (response.isSuccessful) {
                    Toast.makeText(this@CartActivity, "¡Orden creada exitosamente!", Toast.LENGTH_LONG).show()
                    CartManager.clearCart()
                    
                    etCartAddress.text.clear()
                    etCartPostalCode.text.clear()
                    getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE).edit().apply {
                        remove("user_address")
                        remove("user_postal_code")
                    }.apply()
                    
                    startActivity(Intent(this@CartActivity, HomeActivity::class.java))
                    finish()
                } else if (response.code() == 401) {
                    Toast.makeText(this@CartActivity, "Sesión expirada. Por favor, cierra sesión en tu perfil y vuelve a ingresar.", Toast.LENGTH_LONG).show()
                } else {
                    Toast.makeText(this@CartActivity, "Error al crear la orden: ${response.code()}", Toast.LENGTH_LONG).show()
                }
            }

            override fun onFailure(call: Call<okhttp3.ResponseBody>, t: Throwable) {
                pbCart.visibility = View.GONE
                btnCheckout.isEnabled = true
                Toast.makeText(this@CartActivity, "Error de conexión: ${t.message}", Toast.LENGTH_LONG).show()
            }
        })
    }
}
