package dev.usbreverse.lab;

import android.content.Context;
import android.content.res.Configuration;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.drawable.Drawable;
import android.util.DisplayMetrics;
import android.view.View;

/** Decorative PC-to-phone cable diagram scaling to the view width. */
final class LinkView extends View {
    enum State {
        NONE,
        READY,
        CONNECTING,
        CONNECTED,
        ATTENTION,
        BLOCKED
    }

    private static final float ART_W = 294f;
    private static final float ART_H = 272f;
    private static final float PANEL_W = 364f;
    private static final float PANEL_H = 336f;

    private State state = State.READY;

    private final Paint fillPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint strokePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint cablePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint labelPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF rect = new RectF();
    private final Path path = new Path();
    private final Drawable globe;
    private final String pcLabel;

    LinkView(Context context) {
        super(context);
        // The heading and lead text convey the same connection state for screen readers.
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
        fillPaint.setStyle(Paint.Style.FILL);
        strokePaint.setStyle(Paint.Style.STROKE);
        strokePaint.setStrokeCap(Paint.Cap.ROUND);
        strokePaint.setStrokeJoin(Paint.Join.ROUND);
        cablePaint.setStyle(Paint.Style.STROKE);
        cablePaint.setStrokeCap(Paint.Cap.ROUND);
        cablePaint.setStrokeJoin(Paint.Join.ROUND);
        labelPaint.setTextAlign(Paint.Align.CENTER);
        labelPaint.setTypeface(context.getResources().getFont(R.font.hanken_grotesk_medium));
        Drawable loaded = context.getDrawable(R.drawable.ic_globe);
        globe = loaded == null ? null : loaded.mutate();
        pcLabel = context.getString(R.string.diagram_your_pc);
    }

    void setState(State next) {
        if (next != null && next != state) {
            state = next;
            invalidate();
        }
    }

    private float dp(float value) {
        return value * getResources().getDisplayMetrics().density;
    }

    private int color(int resId) {
        return getContext().getColor(resId);
    }

    private int withAlpha(int argb, int alpha) {
        return (argb & 0x00FFFFFF) | (alpha << 24);
    }

    @Override
    protected void onMeasure(int widthMeasureSpec, int heightMeasureSpec) {
        DisplayMetrics dm = getResources().getDisplayMetrics();
        Configuration cfg = getResources().getConfiguration();
        int width = MeasureSpec.getSize(widthMeasureSpec);
        if (width <= 0) {
            width = dm.widthPixels;
        }
        int idealHeight = Math.round(width * (PANEL_H / PANEL_W));
        int maxHeight;
        if (cfg.orientation == Configuration.ORIENTATION_LANDSCAPE) {
            maxHeight = Math.max(Math.round(dp(140)), Math.round(dm.heightPixels * 0.42f));
        } else if (cfg.fontScale >= 1.5f) {
            maxHeight = Math.max(Math.round(dp(170)), Math.round(dm.heightPixels * 0.30f));
        } else {
            maxHeight = Math.round(dm.heightPixels * 0.44f);
        }
        int desiredHeight = Math.min(idealHeight, maxHeight);
        int heightMode = MeasureSpec.getMode(heightMeasureSpec);
        int heightSize = MeasureSpec.getSize(heightMeasureSpec);
        int height;
        if (heightMode == MeasureSpec.EXACTLY) {
            height = heightSize;
        } else if (heightMode == MeasureSpec.AT_MOST) {
            height = Math.min(desiredHeight, heightSize);
        } else {
            height = desiredHeight;
        }
        setMeasuredDimension(width, Math.max(height, Math.round(dp(120))));
    }

    private float x(float originX, float scale, float u) {
        return originX + u * scale;
    }

    private float y(float originY, float scale, float v) {
        return originY + v * scale;
    }

    @Override
    protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        float w = getWidth();
        float h = getHeight();
        if (w <= 0 || h <= 0) {
            return;
        }

        int surface = color(R.color.surface);
        int ink = color(R.color.ink);
        int muted = color(R.color.muted);
        int accent = color(R.color.accent);
        int onAccent = color(R.color.on_accent);
        int warn = color(R.color.warn);
        int error = color(R.color.error);

        int panelColor;
        switch (state) {
            case CONNECTED:
                panelColor = color(R.color.accent_soft);
                break;
            case ATTENTION:
                panelColor = color(R.color.warn_soft);
                break;
            case BLOCKED:
                panelColor = color(R.color.error_soft);
                break;
            default:
                panelColor = color(R.color.canvas);
                break;
        }

        // Rounded panel background (r20).
        fillPaint.setColor(panelColor);
        rect.set(0f, 0f, w, h);
        float panelRadius = dp(20);
        canvas.drawRoundRect(rect, panelRadius, panelRadius, fillPaint);

        float padX = Math.max(dp(16), w * (35f / PANEL_W));
        float padY = Math.max(dp(14), h * (32f / PANEL_H));
        float scale = Math.min((w - 2f * padX) / ART_W, (h - 2f * padY) / ART_H);
        if (scale <= 0f) {
            return;
        }
        float ox = (w - ART_W * scale) * 0.5f;
        float oy = (h - ART_H * scale) * 0.5f;

        int deviceColor = state == State.CONNECTED ? accent : muted;
        int cableColor;
        int pcPlugColor;
        int phonePlugColor;
        switch (state) {
            case CONNECTED:
                cableColor = accent;
                pcPlugColor = accent;
                phonePlugColor = accent;
                break;
            case CONNECTING:
                cableColor = withAlpha(muted, 89); // 35% opacity base cable
                pcPlugColor = accent;
                phonePlugColor = withAlpha(muted, 89);
                break;
            case ATTENTION:
                cableColor = warn;
                pcPlugColor = warn;
                phonePlugColor = warn;
                break;
            case BLOCKED:
                cableColor = error;
                pcPlugColor = error;
                phonePlugColor = error;
                break;
            default:
                cableColor = muted;
                pcPlugColor = muted;
                phonePlugColor = muted;
                break;
        }

        // 1. Cable path.
        cablePaint.setStrokeWidth(4f * scale);
        cablePaint.setColor(cableColor);
        path.reset();
        if (state == State.NONE) {
            path.moveTo(x(ox, scale, 136), y(oy, scale, 64));
            path.lineTo(x(ox, scale, 164), y(oy, scale, 64));
            path.cubicTo(
                    x(ox, scale, 182), y(oy, scale, 64),
                    x(ox, scale, 188), y(oy, scale, 72),
                    x(ox, scale, 188), y(oy, scale, 92));
            path.lineTo(x(ox, scale, 188), y(oy, scale, 176));
            canvas.drawPath(path, cablePaint);

            // Loose cable plug at end (x181 y176 w14 h16 and x184 y192 w8 h8).
            fillPaint.setColor(muted);
            rect.set(
                    x(ox, scale, 181), y(oy, scale, 176),
                    x(ox, scale, 195), y(oy, scale, 192));
            canvas.drawRoundRect(rect, 2f * scale, 2f * scale, fillPaint);
            rect.set(
                    x(ox, scale, 184), y(oy, scale, 192),
                    x(ox, scale, 192), y(oy, scale, 200));
            canvas.drawRoundRect(rect, 1f * scale, 1f * scale, fillPaint);
        } else {
            path.moveTo(x(ox, scale, 136), y(oy, scale, 64));
            path.lineTo(x(ox, scale, 164), y(oy, scale, 64));
            path.cubicTo(
                    x(ox, scale, 182), y(oy, scale, 64),
                    x(ox, scale, 188), y(oy, scale, 72),
                    x(ox, scale, 188), y(oy, scale, 92));
            path.lineTo(x(ox, scale, 188), y(oy, scale, 236));
            path.cubicTo(
                    x(ox, scale, 188), y(oy, scale, 256),
                    x(ox, scale, 198), y(oy, scale, 262),
                    x(ox, scale, 216), y(oy, scale, 262));
            path.lineTo(x(ox, scale, 234), y(oy, scale, 262));
            path.cubicTo(
                    x(ox, scale, 250), y(oy, scale, 262),
                    x(ox, scale, 258), y(oy, scale, 254),
                    x(ox, scale, 258), y(oy, scale, 240));
            canvas.drawPath(path, cablePaint);

            if (state == State.CONNECTING) {
                cablePaint.setColor(accent);
                path.reset();
                path.moveTo(x(ox, scale, 136), y(oy, scale, 64));
                path.lineTo(x(ox, scale, 164), y(oy, scale, 64));
                path.cubicTo(
                        x(ox, scale, 182), y(oy, scale, 64),
                        x(ox, scale, 188), y(oy, scale, 72),
                        x(ox, scale, 188), y(oy, scale, 92));
                path.lineTo(x(ox, scale, 188), y(oy, scale, 160));
                canvas.drawPath(path, cablePaint);
            }
        }

        // 2. PC plug (x138 y56 w18 h16 r2).
        fillPaint.setColor(pcPlugColor);
        rect.set(
                x(ox, scale, 138), y(oy, scale, 56),
                x(ox, scale, 156), y(oy, scale, 72));
        canvas.drawRoundRect(rect, 2f * scale, 2f * scale, fillPaint);

        // 3. Phone plug (x251 y228 w14 h13 r2), omitted when loose.
        if (state != State.NONE) {
            fillPaint.setColor(phonePlugColor);
            rect.set(
                    x(ox, scale, 251), y(oy, scale, 228),
                    x(ox, scale, 265), y(oy, scale, 241));
            canvas.drawRoundRect(rect, 2f * scale, 2f * scale, fillPaint);
        }

        // 4. PC monitor (x2 y2 w136 h88 r8), stand (M70 90 V106 M46 107 H94), globe, and label.
        fillPaint.setColor(surface);
        strokePaint.setColor(deviceColor);
        strokePaint.setStrokeWidth(2.5f * scale);
        rect.set(
                x(ox, scale, 2), y(oy, scale, 2),
                x(ox, scale, 138), y(oy, scale, 90));
        canvas.drawRoundRect(rect, 8f * scale, 8f * scale, fillPaint);
        canvas.drawRoundRect(rect, 8f * scale, 8f * scale, strokePaint);

        canvas.drawLine(
                x(ox, scale, 70), y(oy, scale, 90),
                x(ox, scale, 70), y(oy, scale, 106),
                strokePaint);
        canvas.drawLine(
                x(ox, scale, 46), y(oy, scale, 107),
                x(ox, scale, 94), y(oy, scale, 107),
                strokePaint);

        if (globe != null) {
            globe.setTint(deviceColor);
            globe.setBounds(
                    Math.round(x(ox, scale, 50)),
                    Math.round(y(oy, scale, 26)),
                    Math.round(x(ox, scale, 90)),
                    Math.round(y(oy, scale, 66)));
            globe.draw(canvas);
        }

        labelPaint.setColor(ink);
        labelPaint.setTextSize(13.5f * scale);
        canvas.drawText(pcLabel, x(ox, scale, 70), y(oy, scale, 127), labelPaint);

        // 5. Phone (x224 y106 w68 h122 r12), speaker (M250 117 H266), optional checkmark.
        fillPaint.setColor(surface);
        strokePaint.setColor(deviceColor);
        strokePaint.setStrokeWidth(2.5f * scale);
        rect.set(
                x(ox, scale, 224), y(oy, scale, 106),
                x(ox, scale, 292), y(oy, scale, 228));
        canvas.drawRoundRect(rect, 12f * scale, 12f * scale, fillPaint);
        canvas.drawRoundRect(rect, 12f * scale, 12f * scale, strokePaint);

        canvas.drawLine(
                x(ox, scale, 250), y(oy, scale, 117),
                x(ox, scale, 266), y(oy, scale, 117),
                strokePaint);

        if (state == State.CONNECTED) {
            strokePaint.setColor(accent);
            strokePaint.setStrokeWidth(3f * scale);
            path.reset();
            path.moveTo(x(ox, scale, 249), y(oy, scale, 168));
            path.lineTo(x(ox, scale, 256), y(oy, scale, 175));
            path.lineTo(x(ox, scale, 269), y(oy, scale, 161));
            canvas.drawPath(path, strokePaint);
        }

        // 6. Status disc at (188, 164) r12.
        if (state == State.CONNECTED) {
            fillPaint.setColor(accent);
            canvas.drawCircle(x(ox, scale, 188), y(oy, scale, 164), 12f * scale, fillPaint);

            strokePaint.setColor(onAccent);
            strokePaint.setStrokeWidth(2.5f * scale);
            path.reset();
            path.moveTo(x(ox, scale, 182), y(oy, scale, 161));
            path.lineTo(x(ox, scale, 188), y(oy, scale, 167));
            path.lineTo(x(ox, scale, 194), y(oy, scale, 161));
            canvas.drawPath(path, strokePaint);
        } else if (state == State.ATTENTION || state == State.BLOCKED) {
            fillPaint.setColor(state == State.ATTENTION ? warn : error);
            canvas.drawCircle(x(ox, scale, 188), y(oy, scale, 164), 12f * scale, fillPaint);

            strokePaint.setColor(onAccent);
            strokePaint.setStrokeWidth(2.4f * scale);
            canvas.drawLine(
                    x(ox, scale, 188), y(oy, scale, 158),
                    x(ox, scale, 188), y(oy, scale, 165.5f),
                    strokePaint);
            fillPaint.setColor(onAccent);
            canvas.drawCircle(x(ox, scale, 188), y(oy, scale, 170), 1.4f * scale, fillPaint);
        }
    }
}
