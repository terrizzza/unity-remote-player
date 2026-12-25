plugins { id("com.android.application") }

android {
    namespace = "com.terrizzza.remoteplayer"
    compileSdk = 36
    defaultConfig {
        applicationId = "com.terrizzza.remoteplayer"
        minSdk = 30
        targetSdk = 36
        versionCode = 1
        versionName = "0.1.0"
    }
    sourceSets["main"].assets.directories.add("../../Desktop/ui") // the same connection form as the desktop app
}
