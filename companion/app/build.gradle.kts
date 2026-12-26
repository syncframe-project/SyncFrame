plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.syncframe.link"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.syncframe.link"
        minSdk = 24
        targetSdk = 34
        versionCode = 26
        versionName = "0.3.0-p4"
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
            isMinifyEnabled = false
            isShrinkResources = false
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
    kotlinOptions {
        jvmTarget = "17"
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
}
