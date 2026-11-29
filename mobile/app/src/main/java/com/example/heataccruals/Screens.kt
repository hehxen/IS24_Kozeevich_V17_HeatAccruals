package com.example.heataccruals

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.FileProvider
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.Calendar
import java.util.Locale

private val Accent = Color(0xFFC2410C)
private val Bg = Color(0xFFF6F4F1)
private val Ink = Color(0xFF1F2328)
private val Muted = Color(0xFF5B6168)
private val Danger = Color(0xFFB42318)
private val Success = Color(0xFF14532D)
private val monthNames = listOf(
    "Январь", "Февраль", "Март", "Апрель", "Май", "Июнь",
    "Июль", "Август", "Сентябрь", "Октябрь", "Ноябрь", "Декабрь"
)

// ---- Вспомогательные функции ----
fun periodTitle(p: String): String {
    val parts = p.split("-")
    return if (parts.size == 2) "${monthNames[parts[1].toInt() - 1]} ${parts[0]}" else p
}

fun money(v: Double): String = String.format(Locale("ru", "RU"), "%,.2f ₽", v)
fun gcal(v: Double): String = String.format(Locale("ru", "RU"), "%.3f Гкал", v)
fun methodTitle(m: String): String = if (m.lowercase() == "meter") "По прибору" else "По нормативу"

private fun openPdf(context: Context, file: File) {
    val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", file)
    val intent = Intent(Intent.ACTION_VIEW).apply {
        setDataAndType(uri, "application/pdf")
        addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
    }
    context.startActivity(intent)
}

// ---- Общие элементы оформления (как в макетах Figma) ----
@Composable
fun Page(title: String, onBack: (() -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    Column(
        modifier = Modifier.fillMaxSize().background(Bg).systemBarsPadding().padding(horizontal = 20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            if (onBack != null) TextButton(onClick = onBack) { Text("‹", fontSize = 28.sp, color = Ink) }
            Text(title, fontSize = 24.sp, fontWeight = FontWeight.Bold, color = Ink)
        }
        content()
    }
}

@Composable
fun InfoCard(content: @Composable ColumnScope.() -> Unit) {
    Card(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = Color.White),
        border = BorderStroke(1.dp, Color(0xFFE7E2DC))
    ) {
        Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp), content = content)
    }
}

@Composable
fun InfoRow(label: String, value: String, bold: Boolean = false) {
    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
        Text(label, color = Muted)
        Text(value, color = Ink, fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal)
    }
}

@Composable
fun Chip(text: String, bg: Color = Color(0xFFFBE9DF), fg: Color = Color(0xFF9A3412)) {
    Text(
        text, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, color = fg,
        modifier = Modifier.background(bg, RoundedCornerShape(999.dp)).padding(horizontal = 10.dp, vertical = 4.dp)
    )
}

@Composable
fun MethodChip(method: String) {
    if (method.lowercase() == "meter") Chip(methodTitle(method))
    else Chip(methodTitle(method), Color(0xFFFFF1C2), Color(0xFF713F12))
}

@Composable
fun PrimaryButton(text: String, enabled: Boolean = true, onClick: () -> Unit) {
    Button(
        onClick = onClick, enabled = enabled,
        modifier = Modifier.fillMaxWidth().height(48.dp),
        shape = RoundedCornerShape(12.dp),
        colors = ButtonDefaults.buttonColors(containerColor = Accent)
    ) { Text(text, fontWeight = FontWeight.SemiBold) }
}

@Composable
fun SecondaryButton(text: String, onClick: () -> Unit) {
    OutlinedButton(
        onClick = onClick,
        modifier = Modifier.fillMaxWidth().height(48.dp),
        shape = RoundedCornerShape(12.dp),
        border = BorderStroke(1.5.dp, Accent),
        colors = ButtonDefaults.outlinedButtonColors(contentColor = Accent)
    ) { Text(text, fontWeight = FontWeight.SemiBold) }
}

// ---- Экран 1: вход ----
@Composable
fun LoginScreen(onLoggedIn: (Int) -> Unit) {
    var login by remember { mutableStateOf("ls-0001") }
    var password by remember { mutableStateOf("Pass123!") }
    var error by remember { mutableStateOf<String?>(null) }
    var loading by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    Page("Теплоучёт") {
        Text("Передача показаний и начисления за тепло", color = Muted)
        InfoCard {
            OutlinedTextField(
                value = login, onValueChange = { login = it }, label = { Text("Логин") },
                singleLine = true, modifier = Modifier.fillMaxWidth()
            )
            OutlinedTextField(
                value = password, onValueChange = { password = it }, label = { Text("Пароль") },
                singleLine = true, visualTransformation = PasswordVisualTransformation(),
                modifier = Modifier.fillMaxWidth()
            )
            error?.let { Text(it, color = Danger, fontSize = 13.sp) }
            PrimaryButton(if (loading) "Вход..." else "Войти", enabled = !loading) {
                scope.launch {
                    loading = true
                    error = null
                    try {
                        val r = ApiClient.api.login(LoginRequest(login.trim(), password))
                        if (r.isSuccessful) {
                            val body = r.body()!!
                            if (body.role != "Абонент") error = "Это приложение для абонентов"
                            else if (body.accountIds.isEmpty()) error = "У вас нет лицевых счетов"
                            else {
                                ApiClient.token = body.token
                                onLoggedIn(body.accountIds.first())
                            }
                        } else {
                            error = if (r.code() == 401) "Неверный логин или пароль" else errorMessage(r)
                        }
                    } catch (e: Exception) {
                        error = "Нет связи с сервером"
                    }
                    loading = false
                }
            }
        }
        Text("Демо-данные. Реальные персональные данные не используются.", color = Muted, fontSize = 13.sp)
    }
}

// ---- Экран 2: главная ----
@Composable
fun HomeScreen(accountId: Int, onSend: () -> Unit, onHistory: () -> Unit, onRequest: () -> Unit, onLogout: () -> Unit) {
    var account by remember { mutableStateOf<AccountResponse?>(null) }
    var last by remember { mutableStateOf<AccrualItem?>(null) }
    var error by remember { mutableStateOf<String?>(null) }

    LaunchedEffect(accountId) {
        try {
            val a = ApiClient.api.account(accountId)
            if (a.isSuccessful) account = a.body() else error = errorMessage(a)
            val h = ApiClient.api.accruals(accountId)
            if (h.isSuccessful) last = h.body()?.firstOrNull()
        } catch (e: Exception) {
            error = "Нет связи с сервером"
        }
    }

    Page(account?.account?.let { "${it.number} · дом ${it.buildingCode}" } ?: "Загрузка...") {
        error?.let { Text(it, color = Danger) }
        last?.let { a ->
            InfoCard {
                Text("Начислено за ${periodTitle(a.period)}", color = Muted)
                Text(money(a.total), fontSize = 32.sp, fontWeight = FontWeight.Bold, color = Ink)
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically) {
                    MethodChip(a.method)
                    Text("Объём ${gcal(a.volumeGcal)}", color = Muted, fontSize = 13.sp)
                }
            }
        }
        account?.let { acc ->
            InfoCard {
                val meter = acc.meters.firstOrNull()
                if (meter == null) {
                    Text("Прибора учёта нет", fontWeight = FontWeight.SemiBold, color = Ink)
                    Text("Начисление считается по нормативу", color = Muted, fontSize = 13.sp)
                } else {
                    Text("Прибор учёта", color = Muted)
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically) {
                        Text(meter.serialCode, fontWeight = FontWeight.Bold, color = Ink)
                        Chip(meter.status, Color(0xFFDDF1E4), Success)
                    }
                }
            }
        }
        PrimaryButton("Передать показания", onClick = onSend)
        SecondaryButton("История начислений", onClick = onHistory)
        SecondaryButton("Заявка о неисправности", onClick = onRequest)
        SecondaryButton("Выйти", onClick = onLogout)
    }
}

// ---- Экран 3: передача показания ----
@Composable
fun SendReadingScreen(accountId: Int, onBack: () -> Unit) {
    var meter by remember { mutableStateOf<MeterInfo?>(null) }
    var loaded by remember { mutableStateOf(false) }
    var value by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    var success by remember { mutableStateOf<String?>(null) }
    var sending by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    val cal = Calendar.getInstance()
    val year = cal.get(Calendar.YEAR)
    val month = cal.get(Calendar.MONTH) + 1

    LaunchedEffect(accountId) {
        try {
            val r = ApiClient.api.account(accountId)
            if (r.isSuccessful) meter = r.body()?.meters?.firstOrNull() else error = errorMessage(r)
        } catch (e: Exception) {
            error = "Нет связи с сервером"
        }
        loaded = true
    }

    Page("Показания", onBack) {
        InfoCard {
            Text("Прибор учёта", color = Muted)
            if (meter != null) {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically) {
                    Text(meter!!.serialCode, fontWeight = FontWeight.Bold, color = Ink)
                    Chip(meter!!.status, Color(0xFFDDF1E4), Success)
                }
            } else if (loaded) {
                Text("У этого счёта нет прибора. Начисление считается по нормативу.", color = Ink)
            }
            Text("Период: ${monthNames[month - 1]} $year", color = Muted, fontSize = 13.sp)
        }
        if (meter != null) {
            InfoCard {
                OutlinedTextField(
                    value = value, onValueChange = { value = it; error = null; success = null },
                    label = { Text("Новое показание, Гкал") }, singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
                error?.let { Text(it, color = Danger, fontSize = 13.sp) }
                success?.let { Text(it, color = Success, fontSize = 13.sp) }
            }
            PrimaryButton(if (sending) "Отправка..." else "Отправить", enabled = !sending) {
                val v = value.replace(',', '.').toDoubleOrNull()
                if (v == null) {
                    error = "Введите число"
                } else {
                    scope.launch {
                        sending = true
                        error = null
                        success = null
                        try {
                            val r = ApiClient.api.sendReading(ReadingRequest(meter!!.id, year, month, v))
                            if (r.isSuccessful) success = "Показание принято" else error = errorMessage(r)
                        } catch (e: Exception) {
                            error = "Нет связи с сервером"
                        }
                        sending = false
                    }
                }
            }
        }
    }
}

// ---- Экран 4: история начислений ----
@Composable
fun HistoryScreen(accountId: Int, onBack: () -> Unit, onOpen: (AccrualItem) -> Unit) {
    var items by remember { mutableStateOf<List<AccrualItem>>(emptyList()) }
    var error by remember { mutableStateOf<String?>(null) }

    LaunchedEffect(accountId) {
        try {
            val r = ApiClient.api.accruals(accountId)
            if (r.isSuccessful) items = r.body().orEmpty() else error = errorMessage(r)
        } catch (e: Exception) {
            error = "Нет связи с сервером"
        }
    }

    Page("История начислений", onBack) {
        error?.let { Text(it, color = Danger) }
        LazyColumn(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            items(items) { a ->
                Box(modifier = Modifier.clickable { onOpen(a) }) {
                    InfoCard {
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically) {
                            Text(periodTitle(a.period), fontWeight = FontWeight.Bold, color = Ink)
                            MethodChip(a.method)
                        }
                        InfoRow("Начислено", money(a.total))
                        if (a.recalcDelta != 0.0) {
                            val sign = if (a.recalcDelta > 0) "+" else ""
                            Chip("Перерасчёт $sign${money(a.recalcDelta)}", Color(0xFFDDF1E4), Success)
                        }
                    }
                }
            }
        }
    }
}

// ---- Экран 5: детали начисления и скачивание квитанции ----
@Composable
fun DetailScreen(accountId: Int, a: AccrualItem, onBack: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }

    Page(periodTitle(a.period), onBack) {
        InfoCard {
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically) {
                Text("Способ", color = Muted)
                MethodChip(a.method)
            }
            InfoRow("Объём", gcal(a.volumeGcal))
            InfoRow("Начислено", money(a.amount))
            if (a.recalcDelta != 0.0) {
                val sign = if (a.recalcDelta > 0) "+" else ""
                InfoRow("Перерасчёт", "$sign${money(a.recalcDelta)}")
            }
            InfoRow("Итого", money(a.total), bold = true)
        }
        error?.let { Text(it, color = Danger, fontSize = 13.sp) }
        PrimaryButton(if (busy) "Загрузка..." else "Скачать квитанцию PDF", enabled = !busy) {
            scope.launch {
                busy = true
                error = null
                try {
                    val r = ApiClient.api.receiptPdf(accountId, a.period)
                    if (r.isSuccessful) {
                        val file = withContext(Dispatchers.IO) {
                            val dir = File(context.cacheDir, "receipts").apply { mkdirs() }
                            val f = File(dir, "receipt-${a.period}.pdf")
                            r.body()!!.byteStream().use { input -> f.outputStream().use { input.copyTo(it) } }
                            f
                        }
                        openPdf(context, file)
                    } else {
                        error = errorMessage(r)
                    }
                } catch (e: ActivityNotFoundException) {
                    error = "Нет приложения для просмотра PDF"
                } catch (e: Exception) {
                    error = "Не удалось скачать квитанцию"
                }
                busy = false
            }
        }
    }
}

// ---- Экран 6: заявка о неисправности ----
@Composable
fun RequestScreen(accountId: Int, onBack: () -> Unit) {
    var meter by remember { mutableStateOf<MeterInfo?>(null) }
    var text by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    var success by remember { mutableStateOf<String?>(null) }
    var sending by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    LaunchedEffect(accountId) {
        try {
            val r = ApiClient.api.account(accountId)
            if (r.isSuccessful) meter = r.body()?.meters?.firstOrNull()
        } catch (e: Exception) {
            error = "Нет связи с сервером"
        }
    }

    Page("Заявка", onBack) {
        InfoCard {
            Text("Прибор учёта", color = Muted)
            Text(meter?.serialCode ?: "Не привязан", fontWeight = FontWeight.Bold, color = Ink)
            OutlinedTextField(
                value = text, onValueChange = { text = it; error = null; success = null },
                label = { Text("Описание неисправности") }, minLines = 3,
                modifier = Modifier.fillMaxWidth()
            )
            error?.let { Text(it, color = Danger, fontSize = 13.sp) }
            success?.let { Text(it, color = Success, fontSize = 13.sp) }
        }
        PrimaryButton(if (sending) "Отправка..." else "Отправить заявку", enabled = !sending) {
            if (text.isBlank()) {
                error = "Опишите неисправность"
            } else {
                scope.launch {
                    sending = true
                    error = null
                    success = null
                    try {
                        val r = ApiClient.api.sendRepair(RepairRequestBody(accountId, meter?.id, text.trim()))
                        if (r.isSuccessful) {
                            success = "Заявка отправлена"
                            text = ""
                        } else {
                            error = errorMessage(r)
                        }
                    } catch (e: Exception) {
                        error = "Нет связи с сервером"
                    }
                    sending = false
                }
            }
        }
    }
}
