plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "io.github.daven55663.sentripet"
    compileSdk = 37

    defaultConfig {
        applicationId = "io.github.daven55663.sentripet"
        minSdk = 26
        // 36: on Android 17 the LAN stays reachable without the local-network permission (needed from target 37)
        targetSdk = 36
        versionCode = 1
        versionName = "3.0.0-dev"

        // Notifications away from home go through Firebase Cloud Messaging. Builds made without a Firebase project
        // (these four gradle properties or SENTRIPET_FCM_* variables) never start Firebase; the rest works as before.
        fun fcm(name: String, env: String): String =
            (providers.gradleProperty("sentripet.fcm.$name").orNull ?: System.getenv(env) ?: "").replace("\"", "")
        buildConfigField("String", "FCM_APP_ID", "\"" + fcm("appId", "SENTRIPET_FCM_APP_ID") + "\"")
        buildConfigField("String", "FCM_API_KEY", "\"" + fcm("apiKey", "SENTRIPET_FCM_API_KEY") + "\"")
        buildConfigField("String", "FCM_PROJECT_ID", "\"" + fcm("projectId", "SENTRIPET_FCM_PROJECT_ID") + "\"")
        buildConfigField("String", "FCM_SENDER_ID", "\"" + fcm("senderId", "SENTRIPET_FCM_SENDER_ID") + "\"")
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    // Android 13+: the app's own language in the system settings (en, zh-Hant, zh-Hans, ja, ko)
    androidResources {
        generateLocaleConfig = true
    }

    testOptions {
        unitTests.isReturnDefaultValues = true
    }
}

dependencies {
    val composeBom = platform("androidx.compose:compose-bom:2026.09.00")
    implementation(composeBom)
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.core:core-ktx:1.19.1")
    implementation("androidx.activity:activity-compose:1.13.0")
    implementation("androidx.glance:glance-appwidget:1.2.0")
    implementation("androidx.work:work-runtime-ktx:2.12.0")
    // the QR code scanner of Google Play services: no camera permission, the scanning screen is Google's
    implementation("com.google.android.gms:play-services-code-scanner:16.1.0")
    // notifications away from home (only started in builds with a Firebase project, see defaultConfig)
    implementation("com.google.firebase:firebase-messaging:26.0.2")

    testImplementation("junit:junit:4.13.2")
    // the real org.json for the unit tests (android.jar only has stubs)
    testImplementation("org.json:json:20240303")
}
