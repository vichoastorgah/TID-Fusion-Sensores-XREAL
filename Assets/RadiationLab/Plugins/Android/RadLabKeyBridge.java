package com.radlab;

import android.app.Activity;
import android.util.Log;
import android.view.ActionMode;
import android.view.KeyEvent;
import android.view.Menu;
import android.view.MenuItem;
import android.view.MotionEvent;
import android.view.SearchEvent;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.view.accessibility.AccessibilityEvent;

import com.unity3d.player.UnityPlayer;

/**
 * Reports every hardware key event delivered to the Unity window (key code, action, scan code) to a Unity
 * GameObject, then passes the event on unchanged. Used to identify the physical buttons of the XREAL Beam Pro
 * (e.g. the red side button) and to use them as a "click". It does not replace the activity: it wraps the
 * window callback and delegates every call to the original one.
 */
public final class RadLabKeyBridge {
    private static final String TAG = "RadLabKeyBridge";

    private RadLabKeyBridge() {}

    public static void install(final Activity activity, final String gameObject) {
        if (activity == null) return;
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    Window window = activity.getWindow();
                    Window.Callback original = window.getCallback();
                    if (original instanceof Wrapper) return;
                    window.setCallback(new Wrapper(original, gameObject));
                    Log.i(TAG, "installed on " + activity.getClass().getName());
                } catch (Throwable t) {
                    Log.e(TAG, "install failed", t);
                }
            }
        });
    }

    private static final class Wrapper implements Window.Callback {
        private final Window.Callback o;
        private final String go;

        Wrapper(Window.Callback original, String gameObject) { o = original; go = gameObject; }

        @Override public boolean dispatchKeyEvent(KeyEvent e) {
            try {
                String msg = e.getKeyCode() + "," + e.getAction() + "," + e.getScanCode() + "," + e.getRepeatCount() + ","
                        + KeyEvent.keyCodeToString(e.getKeyCode());
                Log.i(TAG, "key " + msg);
                UnityPlayer.UnitySendMessage(go, "OnAndroidKey", msg);
            } catch (Throwable t) {
                Log.e(TAG, "forward failed", t);
            }
            return o != null && o.dispatchKeyEvent(e);
        }

        @Override public boolean dispatchKeyShortcutEvent(KeyEvent e) { return o != null && o.dispatchKeyShortcutEvent(e); }
        @Override public boolean dispatchTouchEvent(MotionEvent e) { return o != null && o.dispatchTouchEvent(e); }
        @Override public boolean dispatchTrackballEvent(MotionEvent e) { return o != null && o.dispatchTrackballEvent(e); }
        @Override public boolean dispatchGenericMotionEvent(MotionEvent e) { return o != null && o.dispatchGenericMotionEvent(e); }
        @Override public boolean dispatchPopulateAccessibilityEvent(AccessibilityEvent e) { return o != null && o.dispatchPopulateAccessibilityEvent(e); }
        @Override public View onCreatePanelView(int featureId) { return o != null ? o.onCreatePanelView(featureId) : null; }
        @Override public boolean onCreatePanelMenu(int featureId, Menu menu) { return o != null && o.onCreatePanelMenu(featureId, menu); }
        @Override public boolean onPreparePanel(int featureId, View view, Menu menu) { return o != null && o.onPreparePanel(featureId, view, menu); }
        @Override public boolean onMenuOpened(int featureId, Menu menu) { return o != null && o.onMenuOpened(featureId, menu); }
        @Override public boolean onMenuItemSelected(int featureId, MenuItem item) { return o != null && o.onMenuItemSelected(featureId, item); }
        @Override public void onWindowAttributesChanged(WindowManager.LayoutParams attrs) { if (o != null) o.onWindowAttributesChanged(attrs); }
        @Override public void onContentChanged() { if (o != null) o.onContentChanged(); }
        @Override public void onWindowFocusChanged(boolean hasFocus) { if (o != null) o.onWindowFocusChanged(hasFocus); }
        @Override public void onAttachedToWindow() { if (o != null) o.onAttachedToWindow(); }
        @Override public void onDetachedFromWindow() { if (o != null) o.onDetachedFromWindow(); }
        @Override public void onPanelClosed(int featureId, Menu menu) { if (o != null) o.onPanelClosed(featureId, menu); }
        @Override public boolean onSearchRequested() { return o != null && o.onSearchRequested(); }
        @Override public boolean onSearchRequested(SearchEvent searchEvent) { return o != null && o.onSearchRequested(searchEvent); }
        @Override public ActionMode onWindowStartingActionMode(ActionMode.Callback callback) { return o != null ? o.onWindowStartingActionMode(callback) : null; }
        @Override public ActionMode onWindowStartingActionMode(ActionMode.Callback callback, int type) { return o != null ? o.onWindowStartingActionMode(callback, type) : null; }
        @Override public void onActionModeStarted(ActionMode mode) { if (o != null) o.onActionModeStarted(mode); }
        @Override public void onActionModeFinished(ActionMode mode) { if (o != null) o.onActionModeFinished(mode); }
        @Override public void onPointerCaptureChanged(boolean hasCapture) { if (o != null) o.onPointerCaptureChanged(hasCapture); }
    }
}
