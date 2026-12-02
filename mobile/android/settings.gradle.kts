// SentriPet for Android (3.0, #49): shows the usage snapshot that SentriPet on the computer sends (docs/phone-sync.md).
pluginManagement {
    repositories {
        google()
        mavenCentral()
        gradlePluginPortal()
    }
}

dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google()
        mavenCentral()
    }
}

rootProject.name = "SentriPet"
include(":app")
