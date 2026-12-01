package uta.edu.ec.proyecto_final_moviles

import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.text.Editable
import android.text.TextWatcher
import android.view.View
import android.widget.CheckBox
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.ViewModelProvider
import com.google.android.material.button.MaterialButton
import com.google.android.material.textfield.TextInputEditText
import uta.edu.ec.proyecto_final_moviles.domain.repository.OrderItemParam
import uta.edu.ec.proyecto_final_moviles.models.CartManager
import uta.edu.ec.proyecto_final_moviles.presentation.state.UiState
import uta.edu.ec.proyecto_final_moviles.presentation.viewmodel.OrderViewModel
import uta.edu.ec.proyecto_final_moviles.presentation.viewmodel.ViewModelFactory

class PaymentDetailsActivity : AppCompatActivity() {

    companion object {
        const val EXTRA_CUSTOMER_ID = "customer_id"
        const val EXTRA_WALLET_BALANCE = "wallet_balance"
        const val EXTRA_TOTAL = "total_amount"
        const val EXTRA_METHOD = "payment_method"
    }

    private var total = 0.0
    private var customerId = ""
    private lateinit var orderViewModel: OrderViewModel

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        customerId = intent.getStringExtra(EXTRA_CUSTOMER_ID) ?: ""
        total = intent.getDoubleExtra(EXTRA_TOTAL, 0.0)
        val method = intent.getIntExtra(EXTRA_METHOD, 1)

        orderViewModel = ViewModelProvider(this, ViewModelFactory())[OrderViewModel::class.java]
        setupOrderObserver()

        WindowCompat.setDecorFitsSystemWindows(window, false)
        WindowInsetsControllerCompat(window, window.decorView).let { c ->
            c.hide(WindowInsetsCompat.Type.systemBars())
            c.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }
        supportActionBar?.hide()

        when (method) {
            0 -> setupWallet()
            1 -> setupCreditCard()
            2 -> setupPaypal()
            3 -> setupBitcoin()
            else -> setupCreditCard()
        }
    }

    private val emailInputFilter = android.text.InputFilter { source, start, end, _, _, _ ->
        val sb = StringBuilder()
        for (i in start until end) {
            val c = source[i]
            if (c in 'a'..'z' || c in 'A'..'Z' || c in '0'..'9' || c == '@' || c == '.' || c == '_' || c == '-' || c == '+') {
                sb.append(c)
            }
        }
        sb.toString()
    }

    // ─────────────────────────────────────────────
    // 0 · BILLETERA (Amazon Pay style)
    // ─────────────────────────────────────────────
        private fun setupWallet() {
        setContentView(R.layout.activity_payment_wallet)
        setupBackButton()
        val etWalletEmail = findViewById<TextInputEditText>(R.id.etWalletEmail)
        etWalletEmail?.filters = arrayOf(emailInputFilter, android.text.InputFilter.LengthFilter(30))
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        etWalletEmail?.setText(prefs.getString("user_email", ""))
        val btn = findViewById<MaterialButton>(R.id.btnConfirmPayment)
        btn.text = "PAGAR $" + String.format("%.2f", total)
        btn.setOnClickListener {
            val email = etWalletEmail?.text?.toString()?.trim() ?: ""
            if (email.isNotEmpty() && !android.util.Patterns.EMAIL_ADDRESS.matcher(email).matches()) {
                Toast.makeText(this, "Ingresa un correo o cuenta válida", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            enviarOrden()
        }
    }

    private fun setupCreditCard() {
        setContentView(R.layout.activity_payment_details_card)
        setupBackButton()

        val etCardName = findViewById<TextInputEditText>(R.id.etCardName)
        val etCardNumber = findViewById<TextInputEditText>(R.id.etCardNumber)
        val etExpiry = findViewById<TextInputEditText>(R.id.etExpiry)
        val etCvv = findViewById<TextInputEditText>(R.id.etCvv)
        val tvCardPreviewName = findViewById<TextView>(R.id.tvCardPreviewName)
        val tvCardPreviewNumber = findViewById<TextView>(R.id.tvCardPreviewNumber)
        val tvCardPreviewExpiry = findViewById<TextView>(R.id.tvCardPreviewExpiry)
        val cbSaveCard = findViewById<CheckBox>(R.id.cbSaveCard)
        val btn = findViewById<MaterialButton>(R.id.btnConfirmPayment)
        btn.text = "PAGAR $" + String.format("%.2f", total)

        val strictFilter = android.text.InputFilter { source, start, end, _, _, _ ->
            for (i in start until end) {
                val type = Character.getType(source[i].code)
                if (type == Character.SURROGATE.toInt() || type == Character.OTHER_SYMBOL.toInt()) return@InputFilter ""
            }
            null
        }
        val nameFilter = android.text.InputFilter { source, start, end, dest, dstart, dend ->
            val sb = StringBuilder()
            for (i in start until end) {
                val c = source[i]
                if (Character.isLetter(c) || c == ' ') {
                    if (c == ' ') {
                        if (dstart == 0 && i == start) continue
                        if (dstart > 0 && dest[dstart - 1] == ' ') continue
                    }
                    sb.append(c)
                }
            }
            if (source.isNotEmpty() && sb.isEmpty()) "" else sb.toString()
        }
        val digitsOnly = android.text.InputFilter { source, start, end, _, _, _ ->
            for (i in start until end) if (!source[i].isDigit()) return@InputFilter ""
            null
        }

        etCardName.filters = arrayOf(strictFilter, nameFilter, android.text.InputFilter.LengthFilter(20))
        etCardNumber.filters = arrayOf(strictFilter, digitsOnly, android.text.InputFilter.LengthFilter(16))
        etExpiry.filters = arrayOf(strictFilter, android.text.InputFilter.LengthFilter(5))
        etCvv.filters = arrayOf(strictFilter, digitsOnly, android.text.InputFilter.LengthFilter(4))

        etCardName.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                tvCardPreviewName.text = if (s.isNullOrBlank()) "NOMBRE APELLIDO" else s.toString().uppercase()
            }
            override fun afterTextChanged(s: Editable?) {}
        })

        etCardNumber.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                val raw = s?.toString()?.filter { it.isDigit() } ?: ""
                tvCardPreviewNumber.text = raw.chunked(4).joinToString(" ").padEnd(19, '•')
            }
            override fun afterTextChanged(s: Editable?) {}
        })

        etExpiry.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                tvCardPreviewExpiry.text = if (s.isNullOrBlank()) "MM/AA" else s.toString()
            }
            override fun afterTextChanged(s: Editable?) {
                val txt = s?.toString() ?: return
                if (txt.length == 2 && !txt.contains("/")) {
                    etExpiry.removeTextChangedListener(this)
                    etExpiry.setText("$txt/")
                    etExpiry.setSelection(etExpiry.text?.length ?: 0)
                    etExpiry.addTextChangedListener(this)
                }
            }
        })

        findViewById<View>(R.id.rowSaveCard).setOnClickListener {
            cbSaveCard.isChecked = !cbSaveCard.isChecked
        }

        btn.setOnClickListener {
            val name = etCardName.text.toString().trim()
            val number = etCardNumber.text.toString().replace(" ", "").trim()
            val expiry = etExpiry.text.toString().trim()
            val cvv = etCvv.text.toString().trim()
            val nameRegex = Regex("^[a-zA-ZáéíóúÁÉÍÓÚñÑ]+( [a-zA-ZáéíóúÁÉÍÓÚñÑ]+)*$")
            val expiryRegex = Regex("^(0[1-9]|1[0-2])/[0-9]{2}$")

            val isExpired = if (expiryRegex.matches(expiry)) {
                val parts = expiry.split("/")
                val expMonth = parts[0].toInt()
                val expYear = parts[1].toInt() + 2000
                val cal = java.util.Calendar.getInstance()
                val curYear = cal.get(java.util.Calendar.YEAR)
                val curMonth = cal.get(java.util.Calendar.MONTH) + 1
                expYear < curYear || (expYear == curYear && expMonth < curMonth)
            } else false

            when {
                name.isEmpty() -> Toast.makeText(this, "Ingresa el nombre del titular", Toast.LENGTH_SHORT).show()
                name.length < 3 || !nameRegex.matches(name) -> Toast.makeText(this, "Nombre inválido: solo letras y espacios", Toast.LENGTH_SHORT).show()
                number.length < 13 || number.length > 16 || !number.all { it.isDigit() } -> Toast.makeText(this, "Número de tarjeta debe tener entre 13 y 16 dígitos", Toast.LENGTH_SHORT).show()
                !expiryRegex.matches(expiry) -> Toast.makeText(this, "Fecha de expiración inválida (formato MM/AA, mes 01-12)", Toast.LENGTH_SHORT).show()
                isExpired -> Toast.makeText(this, "La tarjeta se encuentra expirada", Toast.LENGTH_SHORT).show()
                cvv.length !in 3..4 || !cvv.all { it.isDigit() } -> Toast.makeText(this, "CVV debe tener 3 o 4 dígitos numéricos", Toast.LENGTH_SHORT).show()
                else -> enviarOrden()
            }
        }
    }

    private fun setupPaypal() {
        setContentView(R.layout.activity_payment_paypal)
        setupBackButton()
        val etPaypalEmail = findViewById<TextInputEditText>(R.id.etPaypalEmail)
        val etPaypalPassword = findViewById<TextInputEditText>(R.id.etPaypalPassword)
        etPaypalEmail?.filters = arrayOf(emailInputFilter, android.text.InputFilter.LengthFilter(30))
        etPaypalPassword?.filters = arrayOf(android.text.InputFilter.LengthFilter(16))
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        etPaypalEmail?.setText(prefs.getString("user_email", ""))

        val btn = findViewById<MaterialButton>(R.id.btnConfirmPayment)
        btn.text = "Pagar con PayPal"
        btn.setOnClickListener {
            val email = etPaypalEmail?.text?.toString()?.trim() ?: ""
            val pass = etPaypalPassword?.text?.toString() ?: ""
            if (!android.util.Patterns.EMAIL_ADDRESS.matcher(email).matches()) {
                Toast.makeText(this, "Ingresa un correo de PayPal válido", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            if (pass.length < 4) {
                Toast.makeText(this, "Ingresa la contraseña de tu cuenta PayPal", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            enviarOrden()
        }
    }

    private fun setupBitcoin() {
        setContentView(R.layout.activity_payment_bitcoin)
        setupBackButton()
        val etBtcAddress = findViewById<TextInputEditText>(R.id.etBtcAddress)
        val btcFilter = android.text.InputFilter { source, start, end, _, _, _ ->
            val sb = StringBuilder()
            for (i in start until end) {
                val c = source[i]
                if (c in 'a'..'z' || c in 'A'..'Z' || c in '0'..'9') sb.append(c)
            }
            sb.toString()
        }
        etBtcAddress?.filters = arrayOf(btcFilter, android.text.InputFilter.LengthFilter(45))
        val btn = findViewById<MaterialButton>(R.id.btnConfirmPayment)
        btn.text = "CONFIRMAR PAGO"
        btn.setOnClickListener {
            val btc = etBtcAddress?.text?.toString()?.trim() ?: ""
            if (btc.length !in 26..45 || !btc.all { it.isLetterOrDigit() }) {
                Toast.makeText(this, "Dirección Bitcoin inválida (26 a 45 caracteres alfanuméricos)", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            enviarOrden()
        }
    }

    private fun setupBackButton() {
        findViewById<android.widget.ImageButton>(R.id.btnBack)?.setOnClickListener { finish() }
    }

    private fun setupOrderObserver() {
        orderViewModel.orderCreationState.observe(this) { state ->
            val btn = findViewById<MaterialButton>(R.id.btnConfirmPayment)
            when (state) {
                is UiState.Loading -> {
                    btn?.isEnabled = false
                    btn?.text = "Procesando..."
                }
                is UiState.Success -> {
                    startActivity(Intent(this@PaymentDetailsActivity, PaymentSuccessActivity::class.java).apply {
                        putExtra(PaymentSuccessActivity.EXTRA_TOTAL, total)
                        flags = Intent.FLAG_ACTIVITY_CLEAR_TOP
                    })
                    finish()
                }
                is UiState.Error -> {
                    btn?.isEnabled = true
                    btn?.text = "Reintentar"
                    // resumen de cambio: mostrar alerta clara cuando no se puede comprar por bloqueo
                    val mensajeError = state.message.ifBlank { "No se puede comprar" }
                    Toast.makeText(this@PaymentDetailsActivity, mensajeError, Toast.LENGTH_LONG).show()
                    mostrarAlertaBloqueoCompra(mensajeError)
                }
                is UiState.Idle -> { }
            }
        }
    }

    // resumen de cambio: dialogo visible indicando que no se puede comprar y debe desbloquear en odoo (sin cerrar la compra)
    private fun mostrarAlertaBloqueoCompra(mensaje: String) {
        val tituloRojo = android.text.SpannableString("No se puede comprar").apply {
            setSpan(android.text.style.ForegroundColorSpan(android.graphics.Color.parseColor("#DC2626")), 0, length, 0)
            setSpan(android.text.style.StyleSpan(android.graphics.Typeface.BOLD), 0, length, 0)
        }
        com.google.android.material.dialog.MaterialAlertDialogBuilder(this)
            .setTitle(tituloRojo)
            .setMessage(mensaje)
            .setPositiveButton("Entendido") { dialog, _ -> dialog.dismiss() }
            .setCancelable(false)
            .show()
    }

    private fun enviarOrden() {
        val prefs = getSharedPreferences("NorthwindPrefs", Context.MODE_PRIVATE)
        val shipCity = prefs.getString("user_city", "Quito") ?: "Quito"
        val shipCountry = prefs.getString("user_country", "Ecuador") ?: "Ecuador"
        val shipAddress = prefs.getString("user_address", "N/A") ?: "N/A"
        val shipPostalCode = prefs.getString("user_postal_code", "000000") ?: "000000"

        val items = CartManager.items.map {
            OrderItemParam(it.product.id, it.product.unitPrice, it.quantity)
        }

        orderViewModel.createOrder(
            customerId = customerId,
            shipAddress = shipAddress,
            shipCity = shipCity,
            shipCountry = shipCountry,
            shipPostalCode = shipPostalCode,
            items = items
        )
    }
}
