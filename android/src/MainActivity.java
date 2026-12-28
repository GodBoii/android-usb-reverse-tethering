package dev.usbreverse.lab;

import android.app.Activity;
import android.content.Intent;
import android.content.res.Configuration;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.VpnService;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Public launcher. Configuration and auto-start extras are intentionally ignored. */
public final class MainActivity extends Activity {
    private enum ActionMode {
        NONE,
        CONNECT,
        STOP
    }

    private final Handler handler = new Handler(Looper.getMainLooper());

    private Typeface fontRegular;
    private Typeface fontMedium;
    private Typeface fontSemiBold;

    private LinkView linkView;
    private TextView statusHeading;
    private TextView statusLead;

    private LinearLayout notPairedBlock;
    private LinearLayout infoBlock;
    private TextView infoText;
    private LinearLayout connectedBlock;
    private LinearLayout checklistBlock;
    private TextView checkRow1;
    private TextView checkRow2;
    private TextView checkRow3;
    private View checkDivider3;
    private TextView errorDetail;

    private FrameLayout buttonBar;
    private Button actionButton;
    private ActionMode actionMode = ActionMode.NONE;
    private Boolean lastButtonPrimary;

    private final Runnable refresh =
            new Runnable() {
                @Override
                public void run() {
                    updateUi();
                    handler.postDelayed(this, 1000);
                }
            };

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
        topBar.setPadding(dp(24), dp(4), dp(12), dp(4));

        TextView appTitle = new TextView(this);
        appTitle.setText(R.string.main_title);
        appTitle.setTextSize(20f);
        appTitle.setTextColor(ink);
        appTitle.setTypeface(fontSemiBold);
        appTitle.setSingleLine(true);
        appTitle.setEllipsize(TextUtils.TruncateAt.END);
        topBar.addView(
                appTitle,
                new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f));

        ImageButton settingsButton = new ImageButton(this);
        settingsButton.setImageDrawable(UiChrome.tintedIcon(this, R.drawable.ic_settings, ink));
        settingsButton.setScaleType(ImageView.ScaleType.CENTER_INSIDE);
        settingsButton.setBackground(UiChrome.iconRipple(this));
        settingsButton.setContentDescription(getString(R.string.main_settings_cd));
        settingsButton.setOnClickListener(
                view -> startActivity(new Intent(this, SettingsActivity.class)));
        topBar.addView(settingsButton, new LinearLayout.LayoutParams(dp(48), dp(48)));

        root.addView(
                topBar,
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT));

        // Scrollable main content.
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(24), dp(8), dp(24), dp(24));

        linkView = new LinkView(this);
        LinearLayout main = root;
        if (getResources().getConfiguration().orientation == Configuration.ORIENTATION_LANDSCAPE) {
            // Side by side, so the status stays visible on a short screen.
            LinearLayout columns = new LinearLayout(this);
            LinearLayout.LayoutParams linkParams =
                    new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 2f);
            linkParams.setMargins(dp(24), dp(8), 0, dp(20));
            columns.addView(linkView, linkParams);
            main = new LinearLayout(this);
            main.setOrientation(LinearLayout.VERTICAL);
            columns.addView(
                    main,
                    new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 3f));
            root.addView(
                    columns,
                    new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f));
        } else {
            LinearLayout.LayoutParams linkParams =
                    new LinearLayout.LayoutParams(
                            LinearLayout.LayoutParams.MATCH_PARENT,
                            LinearLayout.LayoutParams.WRAP_CONTENT);
            linkParams.bottomMargin = dp(28);
            content.addView(linkView, linkParams);
        }

        statusHeading = new TextView(this);
        statusHeading.setTextSize(30f);
        statusHeading.setTextColor(ink);
        statusHeading.setTypeface(fontSemiBold);
        statusHeading.setAccessibilityHeading(true);
        statusHeading.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        content.addView(
                statusHeading,
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT));

        statusLead = new TextView(this);
        statusLead.setTextSize(15f);
        statusLead.setTextColor(muted);
        statusLead.setTypeface(fontRegular);
        statusLead.setLineSpacing(0f, 1.3f);
        LinearLayout.LayoutParams leadParams =
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT);
        leadParams.topMargin = dp(8);
        content.addView(statusLead, leadParams);

        notPairedBlock = buildNotPairedBlock();
        content.addView(notPairedBlock, blockParams(24));

        infoBlock = buildInfoBlock();
        content.addView(infoBlock, blockParams(24));

        connectedBlock = buildConnectedBlock();
        content.addView(connectedBlock, blockParams(24));

        checklistBlock = buildChecklistBlock();
        content.addView(checklistBlock, blockParams(20));

        errorDetail = new TextView(this);
        errorDetail.setTextSize(13f);
        errorDetail.setTextColor(muted);
        errorDetail.setTypeface(fontRegular);
        errorDetail.setLineSpacing(0f, 1.3f);
        errorDetail.setVisibility(View.GONE);
        LinearLayout.LayoutParams errorParams =
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT);
        errorParams.topMargin = dp(14);
        content.addView(errorDetail, errorParams);

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.addView(
                content,
                new ScrollView.LayoutParams(
                        ScrollView.LayoutParams.MATCH_PARENT,
                        ScrollView.LayoutParams.WRAP_CONTENT));
        main.addView(
                scroll,
                new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f));

        // Pinned single bottom button bar.
        buttonBar = new FrameLayout(this);
        buttonBar.setBackgroundColor(surface);
        buttonBar.setPadding(dp(24), dp(12), dp(24), dp(20));

        actionButton = new Button(this);
        actionButton.setAllCaps(false);
        actionButton.setTextSize(16f);
        actionButton.setTypeface(fontSemiBold);
        actionButton.setMinimumHeight(dp(56));
        actionButton.setPadding(dp(20), dp(14), dp(20), dp(14));
        actionButton.setStateListAnimator(null);
        actionButton.setOnClickListener(view -> onActionClicked());
        buttonBar.addView(
                actionButton,
                new FrameLayout.LayoutParams(
                        FrameLayout.LayoutParams.MATCH_PARENT,
                        FrameLayout.LayoutParams.WRAP_CONTENT));

        main.addView(
                buttonBar,
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT));

        setContentView(root);
        UiChrome.applySystemBarAppearance(this);
        updateUi();
    }

    private LinearLayout.LayoutParams blockParams(int topMarginDp) {
        LinearLayout.LayoutParams params =
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT);
        params.topMargin = dp(topMarginDp);
        return params;
    }

    private LinearLayout buildNotPairedBlock() {
        LinearLayout block = new LinearLayout(this);
        block.setOrientation(LinearLayout.VERTICAL);
        block.setVisibility(View.GONE);
        int[] steps = new int[] {R.string.main_step_1, R.string.main_step_2, R.string.main_step_3};
        for (int i = 0; i < steps.length; i++) {
            LinearLayout row = new LinearLayout(this);
            row.setOrientation(LinearLayout.HORIZONTAL);
            row.setGravity(Gravity.TOP);

            TextView badge = new TextView(this);
            badge.setText(String.valueOf(i + 1));
            badge.setTextSize(13f);
            badge.setTextColor(getColor(R.color.ink));
            badge.setTypeface(fontSemiBold);
            badge.setIncludeFontPadding(false);
            badge.setGravity(Gravity.CENTER);
            badge.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            GradientDrawable circle = new GradientDrawable();
            circle.setShape(GradientDrawable.OVAL);
            circle.setColor(getColor(R.color.control));
            badge.setBackground(circle);
            float scale = Math.max(1f, Math.min(getResources().getConfiguration().fontScale, 2f));
            int badgeSize = Math.round(dp(28) * scale);
            LinearLayout.LayoutParams badgeParams =
                    new LinearLayout.LayoutParams(badgeSize, badgeSize);
            badgeParams.setMarginEnd(dp(14));
            row.addView(badge, badgeParams);

            TextView text = new TextView(this);
            text.setText(steps[i]);
            text.setTextSize(16f);
            text.setTextColor(getColor(R.color.ink));
            text.setTypeface(fontRegular);
            text.setLineSpacing(0f, 1.3f);
            LinearLayout.LayoutParams textParams =
                    new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
            textParams.topMargin = dp(2);
            row.addView(text, textParams);

            LinearLayout.LayoutParams rowParams =
                    new LinearLayout.LayoutParams(
                            LinearLayout.LayoutParams.MATCH_PARENT,
                            LinearLayout.LayoutParams.WRAP_CONTENT);
            if (i > 0) {
                rowParams.topMargin = dp(16);
            }
            block.addView(row, rowParams);
        }
        return block;
    }

    private LinearLayout buildInfoBlock() {
        LinearLayout block = new LinearLayout(this);
        block.setOrientation(LinearLayout.HORIZONTAL);
        block.setGravity(Gravity.TOP);
        block.setVisibility(View.GONE);

        ImageView icon = new ImageView(this);
        icon.setImageDrawable(UiChrome.tintedIcon(this, R.drawable.ic_info, getColor(R.color.muted)));
        icon.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        LinearLayout.LayoutParams iconParams = new LinearLayout.LayoutParams(dp(20), dp(20));
        iconParams.topMargin = dp(2);
        iconParams.setMarginEnd(dp(14));
        block.addView(icon, iconParams);

        infoText = new TextView(this);
        infoText.setTextSize(14f);
        infoText.setTextColor(getColor(R.color.muted));
        infoText.setTypeface(fontRegular);
        infoText.setLineSpacing(0f, 1.35f);
        block.addView(
                infoText,
                new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f));

        return block;
    }

    private LinearLayout buildConnectedBlock() {
        LinearLayout block = new LinearLayout(this);
        block.setOrientation(LinearLayout.VERTICAL);
        block.setVisibility(View.GONE);

        block.addView(UiChrome.divider(this));

        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setPadding(0, dp(16), 0, dp(16));

        ImageView icon = new ImageView(this);
        icon.setImageDrawable(
                UiChrome.tintedIcon(this, R.drawable.ic_lock_closed, getColor(R.color.muted)));
        icon.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        LinearLayout.LayoutParams iconParams = new LinearLayout.LayoutParams(dp(20), dp(20));
        iconParams.setMarginEnd(dp(16));
        row.addView(icon, iconParams);

        LinearLayout textCol = new LinearLayout(this);
        textCol.setOrientation(LinearLayout.VERTICAL);

        TextView title = new TextView(this);
        title.setText(R.string.main_connected_encrypted_title);
        title.setTextSize(16f);
        title.setTextColor(getColor(R.color.ink));
        title.setTypeface(fontMedium);
        textCol.addView(title);

        TextView subtitle = new TextView(this);
        subtitle.setText(R.string.main_connected_encrypted_subtitle);
        subtitle.setTextSize(14f);
        subtitle.setTextColor(getColor(R.color.muted));
        subtitle.setTypeface(fontRegular);
        subtitle.setLineSpacing(0f, 1.3f);
        LinearLayout.LayoutParams subParams =
                new LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT);
        subParams.topMargin = dp(2);
        textCol.addView(subtitle, subParams);

        row.addView(
                textCol,
                new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f));
        block.addView(row);

        block.addView(UiChrome.divider(this));
        return block;
    }

    private LinearLayout buildChecklistBlock() {
        LinearLayout block = new LinearLayout(this);
        block.setOrientation(LinearLayout.VERTICAL);
        block.setVisibility(View.GONE);

        checkRow1 = checklistRow();
        block.addView(checkRow1);
        block.addView(UiChrome.divider(this));

        checkRow2 = checklistRow();
        block.addView(checkRow2);
        block.addView(UiChrome.divider(this));

        checkRow3 = checklistRow();
        block.addView(checkRow3);
        checkDivider3 = UiChrome.divider(this);
        block.addView(checkDivider3);

        return block;
    }

    private TextView checklistRow() {
        TextView view = new TextView(this);
        view.setTextSize(16f);
        view.setTextColor(getColor(R.color.ink));
        view.setTypeface(fontRegular);
        view.setLineSpacing(0f, 1.3f);
        view.setPadding(0, dp(14), 0, dp(14));
        return view;
    }

    private void updateUi() {
        SharedPreferences status = getSharedPreferences("status", MODE_PRIVATE);
        String current = status.getString("state", "disconnected");
        if (current == null) {
            current = "disconnected";
        }

        boolean configured = true;
        try {
            ConnectionConfig.load(this);
        } catch (Exception ignored) {
            configured = false;
        }

        String error = status.getString("last_error", "");
        boolean hasError = error != null && !error.isEmpty();
        // The computer closes the tunnel before it asks this app to stop, so the end of an
        // established session is a normal disconnect or an unplugged cable.
        boolean endedByComputer =
                ("disconnected".equals(current) || "failed".equals(current))
                        && "EOFException".equals(error)
                        && "transfer".equals(status.getString("phase", ""));

        if ("connected".equals(current)) {
            linkView.setState(LinkView.State.CONNECTED);
            setTextIfChanged(statusHeading, getString(R.string.main_state_connected));
            setTextIfChanged(statusLead, getString(R.string.main_lead_connected));
            showDetailBlock(connectedBlock);
            setErrorDetail(null);
            setAction(
                    ActionMode.STOP,
                    false,
                    R.string.main_action_disconnect,
                    R.string.main_action_disconnect_cd);
            return;
        }

        if ("connecting".equals(current)) {
            linkView.setState(LinkView.State.CONNECTING);
            setTextIfChanged(statusHeading, getString(R.string.main_state_connecting));
            setTextIfChanged(statusLead, getString(R.string.main_lead_connecting));
            showDetailBlock(null);
            setErrorDetail(null);
            setAction(
                    ActionMode.STOP,
                    false,
                    R.string.main_action_cancel,
                    R.string.main_action_cancel_cd);
            return;
        }

        if ("configuration_error".equals(current)) {
            linkView.setState(LinkView.State.BLOCKED);
            setTextIfChanged(statusHeading, getString(R.string.main_state_configuration_error));
            setTextIfChanged(statusLead, getString(R.string.main_lead_configuration_error));
            setTextIfChanged(checkRow1, getString(R.string.main_config_check_1));
            setTextIfChanged(checkRow2, getString(R.string.main_config_check_2));
            checkRow3.setVisibility(View.GONE);
            checkDivider3.setVisibility(View.GONE);
            showDetailBlock(checklistBlock);
            setErrorDetail(hasError ? error : null);
            if (configured) {
                setAction(
                        ActionMode.CONNECT,
                        true,
                        R.string.main_action_try_again,
                        R.string.main_action_try_again_cd);
            } else {
                hideAction();
            }
            return;
        }

        if (!configured) {
            linkView.setState(LinkView.State.NONE);
            setTextIfChanged(statusHeading, getString(R.string.main_state_not_paired));
            setTextIfChanged(statusLead, getString(R.string.main_lead_not_paired));
            showDetailBlock(notPairedBlock);
            setErrorDetail(null);
            hideAction();
            return;
        }

        if (endedByComputer) {
            linkView.setState(LinkView.State.NONE);
            setTextIfChanged(statusHeading, getString(R.string.main_state_ended));
            setTextIfChanged(statusLead, getString(R.string.main_lead_ended));
            setTextIfChanged(infoText, getString(R.string.main_ended_note));
            showDetailBlock(infoBlock);
            setErrorDetail(null);
            setAction(
                    ActionMode.CONNECT,
                    true,
                    R.string.main_action_connect,
                    R.string.main_action_connect_cd);
            return;
        }

        // The service reports disconnected right after a failure and keeps the error until the next attempt.
        if ("failed".equals(current) || ("disconnected".equals(current) && hasError)) {
            linkView.setState(LinkView.State.ATTENTION);
            setTextIfChanged(statusHeading, getString(R.string.main_state_failed));
            setTextIfChanged(statusLead, getString(R.string.main_lead_failed));
            setTextIfChanged(checkRow1, getString(R.string.main_failed_check_1));
            setTextIfChanged(checkRow2, getString(R.string.main_failed_check_2));
            setTextIfChanged(checkRow3, getString(R.string.main_failed_check_3));
            checkRow3.setVisibility(View.VISIBLE);
            checkDivider3.setVisibility(View.VISIBLE);
            showDetailBlock(checklistBlock);
            setErrorDetail(hasError ? error : null);
            setAction(
                    ActionMode.CONNECT,
                    true,
                    R.string.main_action_try_again,
                    R.string.main_action_try_again_cd);
            return;
        }

        if ("disconnected".equals(current)) {
            linkView.setState(LinkView.State.READY);
            setTextIfChanged(statusHeading, getString(R.string.main_state_ready));
            setTextIfChanged(statusLead, getString(R.string.main_lead_ready));
            setTextIfChanged(infoText, getString(R.string.main_ready_note));
            showDetailBlock(infoBlock);
            setErrorDetail(null);
            setAction(
                    ActionMode.CONNECT,
                    true,
                    R.string.main_action_connect,
                    R.string.main_action_connect_cd);
            return;
        }

        linkView.setState(LinkView.State.NONE);
        setTextIfChanged(statusHeading, getString(R.string.main_state_unknown));
        setTextIfChanged(statusLead, getString(R.string.main_lead_unknown));
        showDetailBlock(null);
        setErrorDetail(hasError ? error : null);
        setAction(
                ActionMode.STOP,
                false,
                R.string.main_action_disconnect,
                R.string.main_action_disconnect_cd);
    }

    private void showDetailBlock(View active) {
        notPairedBlock.setVisibility(active == notPairedBlock ? View.VISIBLE : View.GONE);
        infoBlock.setVisibility(active == infoBlock ? View.VISIBLE : View.GONE);
        connectedBlock.setVisibility(active == connectedBlock ? View.VISIBLE : View.GONE);
        checklistBlock.setVisibility(active == checklistBlock ? View.VISIBLE : View.GONE);
    }

    private void setErrorDetail(String error) {
        if (error == null || error.isEmpty()) {
            errorDetail.setVisibility(View.GONE);
            return;
        }
        String formatted = getString(R.string.main_error_format, error);
        setTextIfChanged(errorDetail, formatted);
        errorDetail.setVisibility(View.VISIBLE);
    }

    private void hideAction() {
        actionMode = ActionMode.NONE;
        buttonBar.setVisibility(View.GONE);
    }

    private void setAction(ActionMode mode, boolean primary, int textRes, int descriptionRes) {
        actionMode = mode;
        buttonBar.setVisibility(View.VISIBLE);
        setTextIfChanged(actionButton, getString(textRes));
        String description = getString(descriptionRes);
        CharSequence currentDescription = actionButton.getContentDescription();
        if (currentDescription == null || !description.contentEquals(currentDescription)) {
            actionButton.setContentDescription(description);
        }
        if (lastButtonPrimary == null || lastButtonPrimary != primary) {
            lastButtonPrimary = primary;
            applyButtonStyle(primary);
        }
    }

    private void applyButtonStyle(boolean primary) {
        GradientDrawable fill = new GradientDrawable();
        fill.setCornerRadius(dp(28));
        fill.setColor(getColor(primary ? R.color.accent : R.color.control));
        int rippleColor = getColor(primary ? R.color.ripple_on_accent : R.color.ripple);
        actionButton.setBackground(
                new RippleDrawable(ColorStateList.valueOf(rippleColor), fill, null));
        actionButton.setTextColor(getColor(primary ? R.color.on_accent : R.color.ink));
    }

    private void setTextIfChanged(TextView view, String text) {
        // Screen readers announce every update of a live region, so skip unchanged text.
        if (!text.contentEquals(view.getText())) {
            view.setText(text);
        }
    }

    private void onActionClicked() {
        if (actionMode == ActionMode.CONNECT) {
            Intent permission = VpnService.prepare(this);
            if (permission != null) {
                startActivityForResult(permission, 100);
            } else {
                startVpn();
            }
        } else if (actionMode == ActionMode.STOP) {
            stopVpn();
        }
    }

    private void startVpn() {
        getSharedPreferences("secure_connection", MODE_PRIVATE)
                .edit()
                .putBoolean("manual_stop", false)
                .apply();
        startForegroundService(new Intent(this, UsbVpnService.class).setAction("connect"));
        handler.removeCallbacks(refresh);
        handler.post(refresh);
    }

    private void stopVpn() {
        SharedPreferences status = getSharedPreferences("status", MODE_PRIVATE);
        // A stop ends the failed attempt, so its error no longer applies. Setup errors stay.
        if (!"configuration_error".equals(status.getString("state", ""))) {
            status.edit().remove("last_error").apply();
        }
        startService(new Intent(this, UsbVpnService.class).setAction("stop"));
        // Show a cleared error right away instead of waiting for the next tick.
        handler.removeCallbacks(refresh);
        handler.post(refresh);
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request == 100 && result == RESULT_OK) {
            startVpn();
        }
    }

    @Override
    public void onResume() {
        super.onResume();
        handler.post(refresh);
    }

    @Override
    public void onPause() {
        handler.removeCallbacks(refresh);
        super.onPause();
    }

    private int dp(int value) {
        return UiChrome.dp(this, value);
    }
}
