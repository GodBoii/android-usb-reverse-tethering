package dev.usbreverse.lab;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Bundle;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Companion settings: Android VPN settings shortcut, version, license and source links. */
public final class SettingsActivity extends Activity {
    private Typeface fontRegular;
    private Typeface fontMedium;
    private Typeface fontSemiBold;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        fontRegular = getResources().getFont(R.font.hanken_grotesk_regular);
        fontMedium = getResources().getFont(R.font.hanken_grotesk_medium);
        fontSemiBold = getResources().getFont(R.font.hanken_grotesk_semibold);

        int surface = getColor(R.color.surface);
        int ink = getColor(R.color.ink);
        int muted = getColor(R.color.muted);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(surface);
        UiChrome.applyWindowInsets(root);

        // Top app bar.
        LinearLayout topBar = new LinearLayout(this);
        topBar.setOrientation(LinearLayout.HORIZONTAL);
        topBar.setGravity(Gravity.CENTER_VERTICAL);
        topBar.setMinimumHeight(dp(56));
        topBar.setPadding(dp(12), dp(4), dp(24), dp(4));

        ImageButton back = new ImageButton(this);
        back.setImageDrawable(UiChrome.tintedIcon(this, R.drawable.ic_arrow_left, ink));
        back.setScaleType(ImageView.ScaleType.CENTER_INSIDE);
        back.setBackground(UiChrome.iconRipple(this));
        back.setContentDescription(getString(R.string.settings_back_cd));
        back.setOnClickListener(view -> finish());
        topBar.addView(back, new LinearLayout.LayoutParams(dp(48), dp(48)));

        TextView title = new TextView(this);
        title.setText(R.string.settings_title);
        title.setTextSize(20f);
        title.setTextColor(ink);
        title.setTypeface(fontSemiBold);
        title.setAccessibilityHeading(true);
        LinearLayout.LayoutParams titleParams =
                new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
        titleParams.setMarginStart(dp(8));
        topBar.addView(title, titleParams);

        root.addView(
                topBar,
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT));

        // Scrollable list of rows.
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(24), dp(8), dp(24), dp(24));

        content.addView(sectionHeader(R.string.settings_section_connection, muted, 12));
        content.addView(
                row(
                        getString(R.string.settings_no_fallback_title),
                        getString(R.string.settings_no_fallback_subtitle),
                        R.drawable.ic_open,
                        getString(R.string.settings_no_fallback_cd),
                        view -> openVpnSettings()));
        content.addView(UiChrome.divider(this));
        content.addView(
                row(
                        getString(R.string.settings_vpn_title),
                        null,
                        R.drawable.ic_open,
                        getString(R.string.settings_vpn_cd),
                        view -> openVpnSettings()));
        content.addView(UiChrome.divider(this));

        content.addView(sectionHeader(R.string.settings_section_about, muted, 28));
        content.addView(
                row(
                        getString(R.string.settings_version_title),
                        resolveVersionName(),
                        0,
                        null,
                        null));
        content.addView(UiChrome.divider(this));
        content.addView(
                row(
                        getString(R.string.settings_license_title),
                        getString(R.string.settings_license_subtitle),
                        R.drawable.ic_chevron_right,
                        getString(R.string.settings_license_cd),
                        view -> AboutDialog.showLicense(this)));
        content.addView(UiChrome.divider(this));
        content.addView(
                row(
                        getString(R.string.settings_source_title),
                        null,
                        R.drawable.ic_open,
                        getString(R.string.settings_source_cd),
                        view -> openSourceCode()));
        content.addView(UiChrome.divider(this));

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.addView(
                content,
                new ScrollView.LayoutParams(
                        ScrollView.LayoutParams.MATCH_PARENT,
                        ScrollView.LayoutParams.WRAP_CONTENT));
        root.addView(
                scroll,
                new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f));

        setContentView(root);
        UiChrome.applySystemBarAppearance(this);
    }

    private void openVpnSettings() {
        try {
            startActivity(new Intent(Settings.ACTION_VPN_SETTINGS));
        } catch (ActivityNotFoundException ignored) {
            // Leave settings open if the device does not expose the VPN settings activity.
        }
    }

    private void openSourceCode() {
        try {
            startActivity(
                    new Intent(
                            Intent.ACTION_VIEW,
                            Uri.parse(getString(R.string.about_source_url))));
        } catch (ActivityNotFoundException ignored) {
            // Ignore when no browser is installed on the device.
        }
    }

    private String resolveVersionName() {
        try {
            PackageInfo info = getPackageManager().getPackageInfo(getPackageName(), 0);
            if (info != null && info.versionName != null && !info.versionName.isEmpty()) {
                return info.versionName;
            }
        } catch (Exception ignored) {
            // Fall through when package metadata cannot be queried.
        }
        return "";
    }

    private TextView sectionHeader(int textRes, int color, int topMarginDp) {
        TextView view = new TextView(this);
        view.setText(textRes);
        view.setTextSize(14f);
        view.setTextColor(color);
        view.setTypeface(fontSemiBold);
        view.setAccessibilityHeading(true);
        LinearLayout.LayoutParams params =
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT);
        params.topMargin = dp(topMarginDp);
        params.bottomMargin = dp(6);
        view.setLayoutParams(params);
        return view;
    }

    private View row(
            String titleText,
            String subtitleText,
            int trailingIconRes,
            String contentDescription,
            View.OnClickListener onClick) {
        LinearLayout container = new LinearLayout(this);
        container.setOrientation(LinearLayout.HORIZONTAL);
        container.setGravity(Gravity.CENTER_VERTICAL);
        container.setMinimumHeight(dp(56));
        container.setPadding(0, dp(14), 0, dp(14));

        LinearLayout textColumn = new LinearLayout(this);
        textColumn.setOrientation(LinearLayout.VERTICAL);

        TextView titleView = new TextView(this);
        titleView.setText(titleText);
        titleView.setTextSize(16f);
        titleView.setTextColor(getColor(R.color.ink));
        titleView.setTypeface(fontMedium);
        textColumn.addView(titleView);

        if (subtitleText != null && !subtitleText.isEmpty()) {
            TextView subtitleView = new TextView(this);
            subtitleView.setText(subtitleText);
            subtitleView.setTextSize(14f);
            subtitleView.setTextColor(getColor(R.color.muted));
            subtitleView.setTypeface(fontRegular);
            subtitleView.setLineSpacing(0f, 1.3f);
            LinearLayout.LayoutParams subParams =
                    new LinearLayout.LayoutParams(
                            LinearLayout.LayoutParams.MATCH_PARENT,
                            LinearLayout.LayoutParams.WRAP_CONTENT);
            subParams.topMargin = dp(4);
            textColumn.addView(subtitleView, subParams);
        }

        LinearLayout.LayoutParams colParams =
                new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
        if (trailingIconRes != 0) {
            colParams.setMarginEnd(dp(16));
        }
        container.addView(textColumn, colParams);

        if (trailingIconRes != 0) {
            ImageView icon = new ImageView(this);
            icon.setImageDrawable(
                    UiChrome.tintedIcon(this, trailingIconRes, getColor(R.color.muted)));
            icon.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            container.addView(icon, new LinearLayout.LayoutParams(dp(20), dp(20)));
        }

        if (onClick != null) {
            container.setClickable(true);
            container.setFocusable(true);
            container.setBackground(UiChrome.rowRipple(this));
            container.setOnClickListener(onClick);
            if (contentDescription != null) {
                container.setContentDescription(contentDescription);
            }
        }
        return container;
    }

    private int dp(int value) {
        return UiChrome.dp(this, value);
    }
}
