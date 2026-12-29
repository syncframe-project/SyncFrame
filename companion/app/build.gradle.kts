plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "com.syncframe.link"
    compileSdk {
        version = release(37) {
            minorApiLevel = 1
        }
    }

    defaultConfig {
        applicationId = "com.syncframe.link"
        minSdk = 24
        targetSdk = 36
        versionCode = 43
        versionName = "0.5.1"
    }

    androidResources {
        localeFilters += listOf("en", "fa")
    }

    buildFeatures {
        compose = true
    }

    signingConfigs {
        create("release") {
            val envKs = System.getenv("SYNCFRAME_KEYSTORE_PATH")
            storeFile = if (!envKs.isNullOrBlank()) file(envKs) else file("../syncframe-release.p12")
            storeType = if (!envKs.isNullOrBlank() && envKs.endsWith(".jks", ignoreCase = true)) "JKS" else "PKCS12"
            storePassword = System.getenv("SYNCFRAME_KEYSTORE_PASSWORD")?.takeIf { it.isNotBlank() } ?: "SyncFrameRelease2026"
            keyAlias = System.getenv("SYNCFRAME_KEY_ALIAS")?.takeIf { it.isNotBlank() } ?: "syncframe_link"
            keyPassword = System.getenv("SYNCFRAME_KEY_PASSWORD")?.takeIf { it.isNotBlank() } ?: "SyncFrameRelease2026"
            enableV1Signing = true
            enableV2Signing = true
            enableV3Signing = true
        }
    }

    buildTypes {
        release {
            isDebuggable = false
            isJniDebuggable = false
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            signingConfig = signingConfigs.getByName("release")
        }
        debug {
            signingConfig = signingConfigs.getByName("release")
        }
    }

    dependenciesInfo {
        includeInApk = false
        includeInBundle = false
    }

    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
    }

    lint {
        abortOnError = false
        checkReleaseBuilds = false
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.20.0")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.11.0")
    implementation("androidx.activity:activity-compose:1.10.1")
    implementation("androidx.dynamicanimation:dynamicanimation-ktx:1.1.0")
    implementation(platform("androidx.compose:compose-bom:2026.12.00"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.animation:animation")
    implementation("androidx.compose.material3:material3")
}
