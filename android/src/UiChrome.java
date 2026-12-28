package dev.usbreverse.lab;

import android.app.Activity;
import android.content.Context;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.widget.LinearLayout;

/** Shared view chrome helpers for companion activities. */
final class UiChrome {
    private UiChrome() {}

    static int dp(Context context, int value) {
        return Math.round(value * context.getResources().getDisplayMetrics().density);
    }

    static View divider(Context context) {
        View line = new View(context);
        line.setBackgroundColor(context.getColor(R.color.line));
        line.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        line.setLayoutParams(
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT, dp(context, 1)));
        return line;
    }

    static Drawable tintedIcon(Context context, int resId, int tint) {
        Drawable drawable = context.getDrawable(resId);
        if (drawable != null) {
            drawable = drawable.mutate();
            drawable.setTint(tint);
        }
        return drawable;
    }

    static Drawable iconRipple(Context context) {
        GradientDrawable mask = new GradientDrawable();
        mask.setShape(GradientDrawable.OVAL);
        mask.setColor(Color.WHITE);
        return new RippleDrawable(
                ColorStateList.valueOf(context.getColor(R.color.ripple)), null, mask);
    }

    static Drawable rowRipple(Context context) {
        return new RippleDrawable(
                ColorStateList.valueOf(context.getColor(R.color.ripple)),
                null,
                new ColorDrawable(Color.WHITE));
    }

    static void applyWindowInsets(View root) {
        root.setOnApplyWindowInsetsListener(
                (view, insets) -> {
                    // Target SDK 35 and later draws edge to edge, so side bars and cutouts need room too.
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                        android.graphics.Insets bars =
                                insets.getInsets(
                                        WindowInsets.Type.systemBars()
                                                | WindowInsets.Type.displayCutout());
                        view.setPadding(bars.left, bars.top, bars.right, bars.bottom);
                    } else {
                        view.setPadding(
                                insets.getSystemWindowInsetLeft(),
                                insets.getSystemWindowInsetTop(),
                                insets.getSystemWindowInsetRight(),
                                insets.getSystemWindowInsetBottom());
                    }
                    return insets;
                });
    }

    static void applySystemBarAppearance(Activity activity) {
        boolean night =
                (activity.getResources().getConfiguration().uiMode
                                & Configuration.UI_MODE_NIGHT_MASK)
                        == Configuration.UI_MODE_NIGHT_YES;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            WindowInsetsController controller = activity.getWindow().getInsetsController();
            if (controller != null) {
                int mask =
                        WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS
                                | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
                controller.setSystemBarsAppearance(night ? 0 : mask, mask);
            }
        } else {
            int flags =
                    night
                            ? 0
                            : (View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
                                    | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
            activity.getWindow().getDecorView().setSystemUiVisibility(flags);
        }
    }
}
