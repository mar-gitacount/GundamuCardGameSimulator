package com.gcgonline.xtestpost;

import android.app.Activity;
import android.content.ClipData;
import android.content.ContentValues;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.provider.MediaStore;
import android.provider.Settings;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileInputStream;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/**
 * テスト投稿と、本日のAI対戦結果投稿を行う画面。
 */
public class MainActivity extends Activity {
    private static final File GAME_FILES =
            new File("/storage/emulated/0/Android/data/com.DefaultCompany.GcgOnline/files");
    private static final File PUBLIC_JOB_DIR = new File("/storage/emulated/0/GcgOnlineX");
    private static final String GAME_PACKAGE = "com.DefaultCompany.GcgOnline";

    private TextView statusView;
    private TextView autoBattleHelpView;
    private int selectedMatchLimit = 1;
    private final Button[] matchLimitButtons = new Button[4];
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable refreshStatus = new Runnable() {
        @Override
        public void run() {
            statusView.setText(PostJob.status(MainActivity.this));
            handler.postDelayed(this, 500);
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        ScrollView scroll = new ScrollView(this);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        int pad = dp(20);
        root.setPadding(pad, pad, pad, pad);

        TextView title = new TextView(this);
        title.setText("X 投稿");
        title.setTextSize(24);
        root.addView(title);

        TextView help = new TextView(this);
        help.setText("1. ユーザー補助で「X Test Post 自動操作」をオン\n"
                + "2. すべてのファイルへのアクセスを許可\n"
                + "3. 星付きデッキを2つ以上用意する\n"
                + "4. オート対戦、本日の対戦結果、またはテスト投稿");
        help.setTextSize(16);
        help.setPadding(0, dp(12), 0, dp(12));
        root.addView(help);

        Button openA11y = new Button(this);
        openA11y.setText("ユーザー補助の設定を開く");
        openA11y.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                startActivity(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS));
            }
        });
        root.addView(openA11y);

        Button openFiles = new Button(this);
        openFiles.setText("ファイルアクセスを許可");
        openFiles.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                requestAllFilesAccess();
            }
        });
        root.addView(openFiles);

        TextView autoTitle = new TextView(this);
        autoTitle.setText("オート対戦");
        autoTitle.setTextSize(20);
        autoTitle.setPadding(0, dp(20), 0, dp(8));
        root.addView(autoTitle);

        autoBattleHelpView = new TextView(this);
        autoBattleHelpView.setText("対戦回数を選び、対戦を押すと GCG Online が起動し、星付きデッキ同士が戦います。同じデッキ同士は対戦しません。");
        autoBattleHelpView.setTextSize(15);
        autoBattleHelpView.setPadding(0, 0, 0, dp(8));
        root.addView(autoBattleHelpView);

        LinearLayout limitRow = new LinearLayout(this);
        limitRow.setOrientation(LinearLayout.HORIZONTAL);
        int[] limits = new int[] {1, 5, 15, 20};
        for (int i = 0; i < limits.length; i++) {
            final int limit = limits[i];
            Button limitButton = new Button(this);
            limitButton.setText(String.valueOf(limit));
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f);
            lp.setMargins(dp(2), 0, dp(2), 0);
            limitButton.setLayoutParams(lp);
            limitButton.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View v) {
                    selectedMatchLimit = limit;
                    refreshMatchLimitButtons();
                }
            });
            matchLimitButtons[i] = limitButton;
            limitRow.addView(limitButton);
        }
        root.addView(limitRow);
        refreshMatchLimitButtons();

        Button autoBattle = new Button(this);
        autoBattle.setText("対戦");
        autoBattle.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                startStarredAutoBattle();
            }
        });
        root.addView(autoBattle);

        Button today = new Button(this);
        today.setText("本日の対戦結果を投稿");
        today.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                startTodayBattlePost();
            }
        });
        root.addView(today);

        Button post = new Button(this);
        post.setText("テスト投稿する");
        post.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                startTestPost();
            }
        });
        root.addView(post);

        statusView = new TextView(this);
        statusView.setTextSize(16);
        statusView.setPadding(0, dp(16), 0, 0);
        root.addView(statusView);

        scroll.addView(root);
        setContentView(scroll);

        handleIntent(getIntent());
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        handleIntent(intent);
    }

    @Override
    protected void onResume() {
        super.onResume();
        handler.post(refreshStatus);
    }

    @Override
    protected void onPause() {
        handler.removeCallbacks(refreshStatus);
        super.onPause();
    }

    private void handleIntent(Intent intent) {
        if (intent == null) {
            return;
        }
        if (intent.getBooleanExtra("auto_today_post", false)) {
            startTodayBattlePost();
        } else if (intent.getBooleanExtra("auto_post", false)) {
            startTestPost();
        }
    }

    private void refreshMatchLimitButtons() {
        int[] limits = new int[] {1, 5, 15, 20};
        for (int i = 0; i < matchLimitButtons.length; i++) {
            Button button = matchLimitButtons[i];
            if (button == null) {
                continue;
            }
            boolean selected = limits[i] == selectedMatchLimit;
            button.setEnabled(!selected);
            button.setText(selected ? (limits[i] + " 選択中") : String.valueOf(limits[i]));
        }
        if (autoBattleHelpView != null) {
            autoBattleHelpView.setText(
                    "対戦回数 " + selectedMatchLimit
                            + "。対戦を押すと GCG Online が起動し、星付きデッキ同士が戦います。同じデッキ同士は対戦しません。");
        }
    }

    private void startStarredAutoBattle() {
        if (Build.VERSION.SDK_INT >= 30 && !Environment.isExternalStorageManager()) {
            Toast.makeText(this, "ファイルアクセスを許可してください", Toast.LENGTH_LONG).show();
            PostJob.setStatus(this, "ファイルアクセスがオフです");
            requestAllFilesAccess();
            return;
        }

        int starred = countLocalStarredDecks();
        if (starred >= 0 && starred < 2) {
            // ログイン中はクラウド側に星付きがあることがあるので、起動は続ける
            Toast.makeText(this, "ローカルの星付きは " + starred + " 件です。GCG Online 側で確認します", Toast.LENGTH_LONG).show();
        }

        String writeError = writeAutoBattleJob(selectedMatchLimit);

        Intent launch = getPackageManager().getLaunchIntentForPackage(GAME_PACKAGE);
        if (launch == null) {
            Toast.makeText(this, "GCG Online が見つかりません", Toast.LENGTH_LONG).show();
            PostJob.setStatus(this, "GCG Online が見つかりません");
            return;
        }

        launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        launch.putExtra("gcg_star_autobattle", true);
        launch.putExtra("gcg_match_limit", selectedMatchLimit);
        startActivity(launch);
        if (writeError == null) {
            PostJob.setStatus(this, "GCG Online で星付きオート対戦を開始します（" + selectedMatchLimit + " 戦）");
        } else {
            PostJob.setStatus(this, "GCG Online を起動しました（" + selectedMatchLimit + " 戦）。ジョブファイルは省略: " + writeError);
        }
    }

    /** 書ける場所へジョブを置く。全滅しても起動 Extra で続行できるよう、失敗理由だけ返す。 */
    private String writeAutoBattleJob(int matchLimit) {
        String json = "{\"matchLimit\":" + matchLimit
                + ",\"requestedAtUnix\":" + (System.currentTimeMillis() / 1000L) + "}";
        File downloadDir = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS);
        File appDir = getExternalFilesDir(null);
        File[] targets = new File[] {
                new File(PUBLIC_JOB_DIR, "XAutoBattleJob.json"),
                downloadDir == null ? null : new File(downloadDir, "GcgOnlineX_AutoBattleJob.json"),
                appDir == null ? null : new File(appDir, "XAutoBattleJob.json")
        };
        Exception lastError = null;
        int written = 0;
        for (File job : targets) {
            if (job == null) {
                continue;
            }
            try {
                writeJobFile(job, json);
                written++;
            } catch (Exception ex) {
                lastError = ex;
            }
        }
        if (written > 0) {
            return null;
        }
        return lastError != null ? lastError.getMessage() : "対戦ジョブを書けません";
    }

    private void writeJobFile(File job, String json) throws Exception {
        File parent = job.getParentFile();
        if (parent != null && !parent.exists() && !parent.mkdirs()) {
            throw new IllegalStateException("保存先を作れません: " + parent.getAbsolutePath());
        }
        java.io.FileOutputStream out = new java.io.FileOutputStream(job);
        try {
            out.write(json.getBytes("UTF-8"));
        } finally {
            out.close();
        }
    }

    /** ローカル JSON の星付き件数。読めないときは -1。 */
    private int countLocalStarredDecks() {
        File[] files = GAME_FILES.listFiles();
        if (files == null) {
            return -1;
        }
        int count = 0;
        for (File file : files) {
            String name = file.getName();
            if (!file.isFile() || !name.startsWith("Deck_") || !name.endsWith(".json")) {
                continue;
            }
            try {
                String json = readSmallFile(file);
                if (json.contains("\"starred\": true") || json.contains("\"starred\":true")) {
                    count++;
                }
            } catch (Exception ignored) {
            }
        }
        return count;
    }

    private String readSmallFile(File file) throws Exception {
        java.io.FileInputStream in = new java.io.FileInputStream(file);
        try {
            byte[] buf = new byte[(int) Math.min(file.length(), 1024 * 1024)];
            int n = in.read(buf);
            if (n <= 0) {
                return "";
            }
            return new String(buf, 0, n, "UTF-8");
        } finally {
            in.close();
        }
    }

    private void startTodayBattlePost() {
        if (!ensureReady()) {
            return;
        }
        PostJob.setStatus(this, "本日のログと画像を準備しています");
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final TodayBattleBundle bundle = new TodayBattleCollector().collectAndRender(MainActivity.this);
                    handler.post(new Runnable() {
                        @Override
                        public void run() {
                            try {
                                postBattlesToX(bundle, 0);
                            } catch (Exception ex) {
                                PostJob.finish(MainActivity.this, "準備失敗: " + ex.getMessage());
                                Toast.makeText(MainActivity.this, ex.getMessage(), Toast.LENGTH_LONG).show();
                            }
                        }
                    });
                } catch (final Exception ex) {
                    handler.post(new Runnable() {
                        @Override
                        public void run() {
                            PostJob.finish(MainActivity.this, "準備失敗: " + ex.getMessage());
                            Toast.makeText(MainActivity.this, ex.getMessage(), Toast.LENGTH_LONG).show();
                        }
                    });
                }
            }
        }).start();
    }

    private ArrayList<File> battleImages(TodayBattleBundle bundle) {
        ArrayList<File> files = new ArrayList<File>();
        for (File file : bundle.imageFiles) {
            if (file != null && file.isFile()) {
                files.add(file);
            }
        }
        return files;
    }

    private Uri insertJpeg(File file, String displayName) throws Exception {
        ContentValues values = new ContentValues();
        values.put(MediaStore.Images.Media.DISPLAY_NAME, displayName);
        values.put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg");
        if (Build.VERSION.SDK_INT >= 29) {
            values.put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/GcgOnlineX");
            values.put(MediaStore.Images.Media.IS_PENDING, 1);
        }
        Uri uri = getContentResolver().insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values);
        if (uri == null) {
            throw new IllegalStateException("画像の保存に失敗しました");
        }
        OutputStream out = getContentResolver().openOutputStream(uri);
        FileInputStream in = new FileInputStream(file);
        byte[] buf = new byte[8192];
        int n;
        try {
            while ((n = in.read(buf)) >= 0) {
                out.write(buf, 0, n);
            }
            out.flush();
        } finally {
            in.close();
            if (out != null) {
                out.close();
            }
        }
        if (Build.VERSION.SDK_INT >= 29) {
            ContentValues ready = new ContentValues();
            ready.put(MediaStore.Images.Media.IS_PENDING, 0);
            getContentResolver().update(uri, ready, null, null);
        }
        return uri;
    }

    private static final int X_IMAGE_LIMIT = 4;

    private void postBattlesToX(final TodayBattleBundle bundle, final int batchIndex) throws Exception {
        ArrayList<File> allImages = battleImages(bundle);
        int start = batchIndex * X_IMAGE_LIMIT;
        if (start >= allImages.size()) {
            PostJob.finish(this, "投稿操作を実行しました");
            return;
        }
        int end = Math.min(allImages.size(), start + X_IMAGE_LIMIT);
        String stamp = new SimpleDateFormat("yyyyMMdd_HHmmss", Locale.JAPAN).format(new Date());
        for (int i = start; i < end; i++) {
            insertJpeg(allImages.get(i), "gcg_battle_" + stamp + "_" + (i - start + 1) + ".jpg");
        }
        try {
            Thread.sleep(1500);
        } catch (InterruptedException ignored) {
            Thread.currentThread().interrupt();
        }
        String batchText = bundle.tweetText;
        int batchCount = (allImages.size() + X_IMAGE_LIMIT - 1) / X_IMAGE_LIMIT;
        if (batchCount > 1) {
            String dateTime = new SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.JAPAN).format(new Date());
            batchText = TodayBattleCollector.fitTweet(
                    "本日の対戦結果 " + dateTime + " " + (batchIndex + 1) + "/" + batchCount
                            + "\n#GundamCardGame #AutoBattle");
        }
        PostJob.request(this, batchText, true, end - start);
        android.content.ClipboardManager clipboard =
                (android.content.ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        if (clipboard != null) {
            clipboard.setPrimaryClip(ClipData.newPlainText("post", TodayBattleCollector.fitTweet(batchText)));
        }
        PostJob.setStatus(this, "対戦画像 " + (end - start) + "枚をギャラリーへ保存しました");
        Intent launch = getPackageManager().getLaunchIntentForPackage("com.twitter.android");
        if (launch == null) {
            throw new IllegalStateException("Xアプリが見つかりません");
        }
        launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_REORDER_TO_FRONT);
        startActivity(launch);
        handler.postDelayed(new Runnable() {
            @Override
            public void run() {
                if (!PostJob.isPending(MainActivity.this)) {
                    return;
                }
                Intent again = getPackageManager().getLaunchIntentForPackage("com.twitter.android");
                if (again != null) {
                    again.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_REORDER_TO_FRONT);
                    startActivity(again);
                }
                XPostAccessibilityService.startPendingJob();
            }
        }, 800);
        XPostAccessibilityService.startPendingJob();
        watchBatchAndContinue(bundle, batchIndex, allImages.size());
    }

    private void watchBatchAndContinue(final TodayBattleBundle bundle, final int batchIndex, final int imageTotal) {
        handler.postDelayed(new Runnable() {
            @Override
            public void run() {
                if (PostJob.isPending(MainActivity.this)) {
                    handler.postDelayed(this, 800);
                    return;
                }
                String status = PostJob.status(MainActivity.this);
                int nextStart = (batchIndex + 1) * X_IMAGE_LIMIT;
                if (nextStart < imageTotal && status != null && status.contains("投稿操作を実行しました")) {
                    try {
                        postBattlesToX(bundle, batchIndex + 1);
                    } catch (Exception ex) {
                        PostJob.finish(MainActivity.this, "続きの投稿に失敗: " + ex.getMessage());
                    }
                }
            }
        }, 1200);
    }

    private void startTestPost() {
        if (!ensureReady()) {
            return;
        }
        String stamp = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.JAPAN).format(new Date());
        String text = "X test post " + stamp + " JST";
        PostJob.request(this, text, false);

        Intent launch = getPackageManager().getLaunchIntentForPackage("com.twitter.android");
        if (launch == null) {
            PostJob.finish(this, "Xアプリが見つかりません");
            Toast.makeText(this, "Xアプリが見つかりません", Toast.LENGTH_LONG).show();
            return;
        }
        launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        startActivity(launch);
        XPostAccessibilityService.startPendingJob();
    }

    private boolean ensureReady() {
        if (!XPostAccessibilityService.isEnabled(this)) {
            Toast.makeText(this, "先にユーザー補助をオンにしてください", Toast.LENGTH_LONG).show();
            PostJob.setStatus(this, "ユーザー補助がオフです");
            startActivity(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS));
            return false;
        }
        if (Build.VERSION.SDK_INT >= 30 && !Environment.isExternalStorageManager()) {
            Toast.makeText(this, "ファイルアクセスを許可してください", Toast.LENGTH_LONG).show();
            PostJob.setStatus(this, "ファイルアクセスがオフです");
            requestAllFilesAccess();
            return false;
        }
        return true;
    }

    private void requestAllFilesAccess() {
        if (Build.VERSION.SDK_INT >= 30) {
            Intent intent = new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION);
            intent.setData(Uri.parse("package:" + getPackageName()));
            startActivity(intent);
        }
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
