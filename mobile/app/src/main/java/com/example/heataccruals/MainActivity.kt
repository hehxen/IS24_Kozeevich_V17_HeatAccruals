package com.example.heataccruals

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import com.example.heataccruals.ui.theme.HeatAccrualsAppTheme

enum class Screen { Login, Home, Send, History }

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            HeatAccrualsAppTheme {
                App()
            }
        }
    }
}

@Composable
fun App() {
    var screen by remember { mutableStateOf(Screen.Login) }
    var accountId by remember { mutableIntStateOf(0) }

    BackHandler(enabled = screen == Screen.Send || screen == Screen.History) { screen = Screen.Home }

    when (screen) {
        Screen.Login -> LoginScreen { id ->
            accountId = id
            screen = Screen.Home
        }
        Screen.Home -> HomeScreen(
            accountId,
            onSend = { screen = Screen.Send },
            onHistory = { screen = Screen.History },
            onLogout = {
                ApiClient.token = null
                screen = Screen.Login
            }
        )
        Screen.Send -> SendReadingScreen(accountId, onBack = { screen = Screen.Home })
        Screen.History -> HistoryScreen(accountId, onBack = { screen = Screen.Home })
    }
}