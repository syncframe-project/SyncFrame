package com.syncframe.daemon;

import android.content.Context;
import android.content.ContextWrapper;
import android.content.pm.PackageManager;
import java.lang.reflect.Constructor;
import java.lang.reflect.Method;

public final class FakeContext extends ContextWrapper {

    public static final String PACKAGE_NAME = "com.android.shell";
    private static volatile FakeContext instance;

    private FakeContext() { super(resolveBaseContext()); }

    public static FakeContext get() {
        if (instance == null) {
            synchronized (FakeContext.class) {
                if (instance == null) instance = new FakeContext();
            }
        }
        return instance;
    }

    private static Context resolveBaseContext() {
        try {
            Class<?> atCls = Class.forName("android.app.ActivityThread");
            Method sysMain = atCls.getMethod("systemMain");
            Object at = sysMain.invoke(null);
            if (at != null) {
                Method getSysCtx = atCls.getMethod("getSystemContext");
                Context ctx = (Context) getSysCtx.invoke(at);
                if (ctx != null) return ctx;
            }
        } catch (Throwable ignored) {}
        return null;
    }

    @Override public String getPackageName() { return PACKAGE_NAME; }
    @Override public String getOpPackageName() { return PACKAGE_NAME; }
    @Override public Context getApplicationContext() { return this; }
    @Override public Context createPackageContext(String packageName, int flags) throws PackageManager.NameNotFoundException { return this; }
    @Override public Object getSystemService(String name) { Context base = getBaseContext(); return base != null ? base.getSystemService(name) : null; }

    public static Object buildAttributionSource() {
        try {
            Class<?> bldCls = Class.forName("android.content.AttributionSource$Builder");
            Constructor<?> c = bldCls.getConstructor(int.class);
            Object b = c.newInstance(android.os.Process.myUid());
            bldCls.getMethod("setPackageName", String.class).invoke(b, PACKAGE_NAME);
            return bldCls.getMethod("build").invoke(b);
        } catch (Throwable ignored) { return null; }
    }
}
