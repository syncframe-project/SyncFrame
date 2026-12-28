# SyncFrame Link v0.5.1 R8 Full Mode Keep Rules (Compact ~6-8 MB Release APK)
-keep class com.syncframe.link.**Activity { *; }
-keep class com.syncframe.link.**Service { *; }
-keep class com.syncframe.link.**Receiver { *; }
-keep class com.syncframe.link.SyncFrameNotificationListener { *; }
-keep class com.syncframe.link.WidgetHostBridge { *; }
-keep class com.syncframe.link.LinkUiState { *; }
-keep class com.syncframe.link.Stp2TransferClient { *; }
-dontwarn java.lang.invoke.StringConcatFactory
