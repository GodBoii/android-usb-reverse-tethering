package dev.usbreverse.lab;

import android.app.Activity;
import android.app.AlertDialog;
import android.widget.Button;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;

/** Displays bundled GPL-3.0 and third-party font/icon license texts. */
final class AboutDialog {
    static void showLicense(Activity activity) {
        String notice = activity.getString(R.string.about_license_notice);
        String text = readAsset(activity, "LICENSE");
        AlertDialog.Builder builder = new AlertDialog.Builder(activity)
                .setTitle(R.string.about_license_title)
                .setPositiveButton(R.string.about_close, null)
                .setNeutralButton(
                        R.string.about_third_party_button,
                        (dialog, which) -> showThirdPartyLicenses(activity));
        if (text != null) {
            builder.setView(
                    scrollableText(
                            activity,
                            notice
                                    + "\n\n-----------------------------------------------------------\n\n"
                                    + text));
        } else {
            builder.setMessage(notice + "\n\n" + activity.getString(R.string.about_license_fallback));
        }
        showWithoutAllCaps(builder);
    }

    private static void showThirdPartyLicenses(Activity activity) {
        String ofl = readAsset(activity, "OFL.txt");
        String fluent = readAsset(activity, "FLUENT-ICONS-LICENSE.txt");
        StringBuilder combined = new StringBuilder();
        if (ofl != null) {
            combined.append(ofl.trim());
        }
        if (fluent != null) {
            if (combined.length() > 0) {
                combined.append("\n\n-----------------------------------------------------------\n\n");
            }
            combined.append("Fluent System Icons\n\n").append(fluent.trim());
        }
        AlertDialog.Builder builder = new AlertDialog.Builder(activity)
                .setTitle(R.string.about_third_party_title)
                .setPositiveButton(R.string.about_close, null);
        if (combined.length() > 0) {
            builder.setView(scrollableText(activity, combined.toString()));
        } else {
            builder.setMessage(R.string.about_third_party_fallback);
        }
        showWithoutAllCaps(builder);
    }

    private static void showWithoutAllCaps(AlertDialog.Builder builder) {
        AlertDialog dialog = builder.show();
        for (int which : new int[] {
                AlertDialog.BUTTON_POSITIVE,
                AlertDialog.BUTTON_NEGATIVE,
                AlertDialog.BUTTON_NEUTRAL}) {
            Button button = dialog.getButton(which);
            if (button != null) {
                button.setAllCaps(false);
            }
        }
    }

    private static ScrollView scrollableText(Activity activity, String content) {
        int horizontal = UiChrome.dp(activity, 24);
        int vertical = UiChrome.dp(activity, 16);
        TextView view = new TextView(activity);
        view.setText(content);
        view.setTextSize(13f);
        view.setTextColor(activity.getColor(R.color.ink));
        view.setTypeface(activity.getResources().getFont(R.font.hanken_grotesk_regular));
        view.setTextIsSelectable(true);
        view.setPadding(horizontal, vertical, horizontal, vertical);
        ScrollView scroll = new ScrollView(activity);
        scroll.addView(view);
        return scroll;
    }

    private static String readAsset(Activity activity, String name) {
        try (InputStream stream = activity.getAssets().open(name)) {
            ByteArrayOutputStream bytes = new ByteArrayOutputStream();
            byte[] block = new byte[4096];
            int count;
            while ((count = stream.read(block)) >= 0) {
                bytes.write(block, 0, count);
            }
            return new String(bytes.toByteArray(), StandardCharsets.UTF_8);
        } catch (Exception ignored) {
            return null;
        }
    }
}
