package com.example.heataccruals

import com.google.gson.Gson
import okhttp3.Interceptor
import okhttp3.OkHttpClient
import okhttp3.ResponseBody
import retrofit2.Response
import retrofit2.Retrofit
import retrofit2.converter.gson.GsonConverterFactory
import retrofit2.http.Body
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.Path
import retrofit2.http.Streaming

// ---- Модели ответов API ----
data class LoginRequest(val login: String, val password: String)
data class LoginResponse(val token: String, val userId: Int, val role: String, val accountIds: List<Int>)
data class AccountInfo(val id: Int, val number: String, val areaM2: Double, val hasMeter: Boolean, val buildingCode: String)
data class MeterInfo(val id: Int, val serialCode: String, val status: String, val nextVerificationDate: String?)
data class AccountResponse(val account: AccountInfo, val meters: List<MeterInfo>)
data class AccrualItem(
    val id: Int, val period: String, val method: String,
    val volumeGcal: Double, val amount: Double, val recalcDelta: Double, val total: Double
)
data class ReadingRequest(val meterId: Int, val year: Int, val month: Int, val value: Double, val photoPath: String? = null)
data class RepairRequestBody(val accountId: Int, val meterId: Int?, val description: String)
data class ErrorBody(val error: String?)

// ---- Запросы к серверу ----
interface HeatApi {
    @POST("auth/login") suspend fun login(@Body body: LoginRequest): Response<LoginResponse>
    @GET("accounts/{id}") suspend fun account(@Path("id") id: Int): Response<AccountResponse>
    @GET("accounts/{id}/accruals") suspend fun accruals(@Path("id") id: Int): Response<List<AccrualItem>>
    @POST("readings") suspend fun sendReading(@Body body: ReadingRequest): Response<Unit>
    @POST("repair-requests") suspend fun sendRepair(@Body body: RepairRequestBody): Response<Unit>

    @Streaming
    @GET("accounts/{id}/receipt/{period}/pdf")
    suspend fun receiptPdf(@Path("id") id: Int, @Path("period") period: String): Response<ResponseBody>
}

object ApiClient {
    // Телефон по кабелю: после команды adb reverse tcp:5256 tcp:5256 адрес localhost ведёт на ваш компьютер.
    // Эмулятор: замените на http://10.0.2.2:5256/
    const val BASE_URL = "http://localhost:5256/"

    @Volatile
    var token: String? = null

    private val client = OkHttpClient.Builder()
        .addInterceptor(Interceptor { chain ->
            val t = token
            val request = if (t != null)
                chain.request().newBuilder().header("Authorization", "Bearer $t").build()
            else chain.request()
            chain.proceed(request)
        })
        .build()

    val api: HeatApi = Retrofit.Builder()
        .baseUrl(BASE_URL)
        .client(client)
        .addConverterFactory(GsonConverterFactory.create())
        .build()
        .create(HeatApi::class.java)
}

/** Достаёт текст ошибки из ответа сервера вида {"error": "..."}. */
fun errorMessage(r: Response<*>): String {
    val text = try {
        Gson().fromJson(r.errorBody()?.string(), ErrorBody::class.java)?.error
    } catch (e: Exception) {
        null
    }
    return text ?: "Ошибка ${r.code()}"
}
