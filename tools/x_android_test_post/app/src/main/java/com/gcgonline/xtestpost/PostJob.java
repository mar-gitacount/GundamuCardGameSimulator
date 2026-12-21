package com.gcgonline.xtestpost;

import android.content.Context;
import android.content.SharedPreferences;

/**
 * テスト投稿ジョブの受け渡し。Activity とユーザー補助サービスで共有する。
 */
public final class PostJob {
    public static final String PREFS = "x_test_post";
    public static final String KEY_PENDING = "pending";
    public static final String KEY_TEXT = "text";
    public static final String KEY_STATUS = "status";
    public static final String KEY_SHARE_MODE = "share_mode";
    public static final String KEY_IMAGE_COUNT = "image_count";

    private PostJob() {}

    public static SharedPreferences prefs(Context context) {
        return context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    public static void request(Context context, String text) {
        request(context, text, false);
    }

    public static void request(Context context, String text, boolean shareMode) {
        request(context, text, shareMode, shareMode ? 1 : 0);
    }

    public static void request(Context context, String text, boolean shareMode, int imageCount) {
        prefs(context).edit()
                .putBoolean(KEY_PENDING, true)
                .putString(KEY_TEXT, text)
                .putBoolean(KEY_SHARE_MODE, shareMode)
                .putInt(KEY_IMAGE_COUNT, Math.max(0, imageCount))
                .putString(KEY_STATUS, shareMode ? "Xへ画像付き投稿を準備します" : "Xアプリを起動します")
                .apply();
    }

    public static boolean isPending(Context context) {
        return prefs(context).getBoolean(KEY_PENDING, false);
    }

    public static boolean isShareMode(Context context) {
        return prefs(context).getBoolean(KEY_SHARE_MODE, false);
    }

    public static int imageCount(Context context) {
        return prefs(context).getInt(KEY_IMAGE_COUNT, 1);
    }

    public static String text(Context context) {
        return prefs(context).getString(KEY_TEXT, "");
    }

    public static void setStatus(Context context, String status) {
        prefs(context).edit().putString(KEY_STATUS, status).apply();
    }

    public static String status(Context context) {
        return prefs(context).getString(KEY_STATUS, "待機中");
    }

    public static void finish(Context context, String status) {
        prefs(context).edit()
                .putBoolean(KEY_PENDING, false)
                .putBoolean(KEY_SHARE_MODE, false)
                .putString(KEY_STATUS, status)
                .apply();
    }
}
