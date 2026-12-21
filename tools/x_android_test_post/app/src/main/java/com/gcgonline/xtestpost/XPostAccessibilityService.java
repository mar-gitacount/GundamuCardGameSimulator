package com.gcgonline.xtestpost;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.content.Context;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.util.Log;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityManager;
import android.view.accessibility.AccessibilityNodeInfo;

import java.util.ArrayList;
import java.util.List;

/**
 * Xアプリの画面を見て、投稿ボタン操作と本文入力を行う。
 */
public class XPostAccessibilityService extends AccessibilityService {
    private static final String TAG = "XTestPost";
    private static XPostAccessibilityService instance;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private boolean busy;
    private long jobStartedAt;
    private boolean waitingPostConfirm;
    private boolean imagesReady;
    private boolean textEntered;
    private long textEnteredAt;

    public static boolean isEnabled(Context context) {
        if (instance != null) {
            return true;
        }

        AccessibilityManager manager =
                (AccessibilityManager) context.getSystemService(Context.ACCESSIBILITY_SERVICE);
        if (manager != null) {
            List<AccessibilityServiceInfo> enabledServices =
                    manager.getEnabledAccessibilityServiceList(AccessibilityServiceInfo.FEEDBACK_ALL_MASK);
            if (enabledServices != null) {
                for (AccessibilityServiceInfo info : enabledServices) {
                    if (info == null || info.getResolveInfo() == null
                            || info.getResolveInfo().serviceInfo == null) {
                        continue;
                    }
                    String packageName = info.getResolveInfo().serviceInfo.packageName;
                    String className = info.getResolveInfo().serviceInfo.name;
                    if (context.getPackageName().equals(packageName)
                            && className != null
                            && className.contains("XPostAccessibilityService")) {
                        return true;
                    }
                }
            }
        }

        String enabled = Settings.Secure.getString(
                context.getContentResolver(),
                Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES);
        if (enabled == null) {
            return false;
        }
        String target = context.getPackageName() + "/" + XPostAccessibilityService.class.getName();
        String shortTarget = context.getPackageName() + "/.XPostAccessibilityService";
        return enabled.contains(target)
                || enabled.contains(shortTarget)
                || enabled.contains(context.getPackageName());
    }

    public static void startPendingJob() {
        if (instance != null) {
            instance.handler.post(instance.tickRunnable);
        }
    }

    private final Runnable tickRunnable = new Runnable() {
        @Override
        public void run() {
            tick();
        }
    };

    @Override
    public void onServiceConnected() {
        instance = this;
        Log.i(TAG, "service connected");
        if (PostJob.isPending(this)) {
            handler.post(tickRunnable);
        }
    }

    @Override
    public void onAccessibilityEvent(AccessibilityEvent event) {
        if (PostJob.isPending(this)) {
            handler.removeCallbacks(tickRunnable);
            handler.postDelayed(tickRunnable, 250);
        }
    }

    @Override
    public void onInterrupt() {
        // 中断時は次のイベントで再開する
    }

    @Override
    public void onDestroy() {
        handler.removeCallbacks(tickRunnable);
        if (instance == this) {
            instance = null;
        }
        super.onDestroy();
    }

    private void tick() {
        if (!PostJob.isPending(this) || busy) {
            return;
        }
        if (jobStartedAt == 0L) {
            jobStartedAt = System.currentTimeMillis();
            waitingPostConfirm = false;
            imagesReady = false;
            textEntered = false;
            textEnteredAt = 0L;
        }
        long timeoutMs = PostJob.isShareMode(this) ? 120000L : 50000L;
        if (System.currentTimeMillis() - jobStartedAt > timeoutMs) {
            PostJob.finish(this, "タイムアウトしました。Xの画面を確認してください");
            Log.w(TAG, "timeout");
            jobStartedAt = 0L;
            waitingPostConfirm = false;
            return;
        }

        AccessibilityNodeInfo root = findActiveRoot();
        if (root == null) {
            Log.i(TAG, "root null");
            handler.postDelayed(tickRunnable, 400);
            return;
        }

        try {
            busy = true;
            String pkg = root.getPackageName() == null ? "" : root.getPackageName().toString();
            Log.i(TAG, "tick pkg=" + pkg);
            if (PostJob.isShareMode(this) && isPhotoPicker(pkg)) {
                if (attachFromPhotoPicker(root)) {
                    handler.postDelayed(tickRunnable, 700);
                    return;
                }
                PostJob.setStatus(this, "写真の選択待ち");
                handler.postDelayed(tickRunnable, 500);
                return;
            }
            if (!"com.twitter.android".equals(pkg)) {
                PostJob.setStatus(this, "Xアプリの表示待ち");
                handler.postDelayed(tickRunnable, 400);
                return;
            }

            if (findByTextOrDesc(root, "すでに同じポストを送信済みです。") != null
                    || findContains(root, "すでに同じポストを送信済みです")) {
                PostJob.finish(this, "同じ本文の投稿が既にあります");
                waitingPostConfirm = false;
                jobStartedAt = 0L;
                return;
            }

            if (findContains(root, "ポストを保存しますか")) {
                // 画像や本文を入れたあとに閉じるとこの確認が出る。削除すると添付が消える
                if (imagesReady || textEntered) {
                    PostJob.setStatus(this, "投稿画面を維持しています");
                    performGlobalAction(GLOBAL_ACTION_BACK);
                    handler.postDelayed(tickRunnable, 700);
                    return;
                }
                AccessibilityNodeInfo discard = findByTextOrDesc(root, "削除");
                if (discard != null && clickNode(discard)) {
                    PostJob.setStatus(this, "前回の下書きを削除しています");
                    handler.postDelayed(tickRunnable, 700);
                    return;
                }
            }

            if (waitingPostConfirm) {
                AccessibilityNodeInfo stillEditing = findEditText(root);
                if (stillEditing == null) {
                    PostJob.finish(this, "投稿操作を実行しました");
                    waitingPostConfirm = false;
                    jobStartedAt = 0L;
                    return;
                }
                PostJob.setStatus(this, "投稿完了待ち");
                handler.postDelayed(tickRunnable, 500);
                return;
            }

            AccessibilityNodeInfo edit = findEditText(root);
            if (edit != null) {
                String want = TodayBattleCollector.fitTweet(PostJob.text(this));
                String current = readComposerText(edit, root);
                boolean shareMode = PostJob.isShareMode(this);
                boolean textReady = sameTweet(current, want);
                int attached = shareMode ? countAttachedImages(root) : 0;
                int expected = Math.max(1, PostJob.imageCount(this));
                if (shareMode && attached >= expected) {
                    imagesReady = true;
                }
                // 画像を付けたあとに SET_TEXT すると添付が外れるので、本文は先に入れる
                if (!textReady) {
                    if (textEntered && System.currentTimeMillis() - textEnteredAt < 2000L) {
                        PostJob.setStatus(this, "本文の反映待ち");
                        handler.postDelayed(tickRunnable, 400);
                        return;
                    }
                    PostJob.setStatus(this, "本文を入力しています");
                    boolean setOk;
                    if (shareMode && (imagesReady || attached > 0)) {
                        setOk = pasteText(edit, current);
                    } else {
                        setOk = setText(edit, want);
                    }
                    textEntered = setOk;
                    textEnteredAt = System.currentTimeMillis();
                    Log.i(TAG, "setText ok=" + setOk + " currentLen=" + current.length()
                            + " attached=" + attached
                            + " class=" + edit.getClassName());
                    handler.postDelayed(tickRunnable, 800);
                    return;
                }
                if (shareMode && attached < expected) {
                    AccessibilityNodeInfo imageButton = findByTextOrDesc(root, "画像");
                    if (!imagesReady && imageButton == null && dismissHashtagSuggestion(root)) {
                        PostJob.setStatus(this, "ハッシュタグ候補を閉じています");
                        handler.postDelayed(tickRunnable, 700);
                        return;
                    }
                    if (!imagesReady && imageButton != null && clickNode(imageButton)) {
                        PostJob.setStatus(this, "写真を選んでいます " + attached + "/" + expected);
                        handler.postDelayed(tickRunnable, 800);
                        return;
                    }
                    // 画像付き投稿画面には「下書き」が無いことがある。閉じると添付が消える
                    PostJob.setStatus(this, "画像の添付待ち " + attached + "/" + expected);
                    handler.postDelayed(tickRunnable, 500);
                    return;
                }

                AccessibilityNodeInfo post = findComposePostButton(root);
                if (post != null && post.isEnabled()) {
                    PostJob.setStatus(this, "投稿ボタンを押しています");
                    boolean clicked = clickNode(post);
                    Log.i(TAG, "compose post click=" + clicked);
                    if (clicked) {
                        waitingPostConfirm = true;
                        handler.postDelayed(tickRunnable, 800);
                    } else {
                        PostJob.finish(this, "投稿ボタンを押せませんでした");
                        jobStartedAt = 0L;
                    }
                    return;
                }
                PostJob.setStatus(this, "投稿ボタン待ち");
                handler.postDelayed(tickRunnable, 400);
                return;
            }

            AccessibilityNodeInfo fab = findHomeComposeButton(root);
            if (fab != null) {
                PostJob.setStatus(this, "投稿画面を開いています");
                boolean clicked = clickNode(fab);
                Log.i(TAG, "fab click=" + clicked);
                handler.postDelayed(tickRunnable, 700);
                return;
            }

            PostJob.setStatus(this, "Xのホーム画面待ち");
            handler.postDelayed(tickRunnable, 400);
        } catch (Throwable ex) {
            Log.w(TAG, "tick failed", ex);
            handler.postDelayed(tickRunnable, 500);
        } finally {
            busy = false;
            root.recycle();
        }
    }

    private AccessibilityNodeInfo findActiveRoot() {
        AccessibilityNodeInfo root = getRootInActiveWindow();
        if (root != null) {
            return root;
        }
        if (android.os.Build.VERSION.SDK_INT < 21) {
            return null;
        }
        java.util.List<android.view.accessibility.AccessibilityWindowInfo> windows;
        try {
            windows = getWindows();
        } catch (Throwable ex) {
            Log.w(TAG, "getWindows failed", ex);
            return null;
        }
        if (windows == null) {
            return null;
        }
        AccessibilityNodeInfo fallback = null;
        for (android.view.accessibility.AccessibilityWindowInfo window : windows) {
            if (window == null) {
                continue;
            }
            AccessibilityNodeInfo node = window.getRoot();
            if (node == null) {
                continue;
            }
            if (window.isActive() || window.isFocused()) {
                return node;
            }
            if (fallback == null) {
                fallback = node;
            }
        }
        return fallback;
    }

    private boolean clickShareTarget(AccessibilityNodeInfo root) {
        // MIUI の共有シートでは右側の「ポスト」が投稿、左側はチャット
        AccessibilityNodeInfo post = findRightmost(root, "ポスト");
        if (post == null) {
            post = findRightmost(root, "Post");
        }
        if (post == null) {
            return false;
        }
        return clickNode(post);
    }

    private boolean isPhotoPicker(String pkg) {
        return pkg != null && (pkg.contains("photopicker")
                || pkg.contains("providers.media")
                || pkg.contains("gallery"));
    }

    private boolean attachFromPhotoPicker(AccessibilityNodeInfo root) {
        int expected = Math.max(1, PostJob.imageCount(this));
        AccessibilityNodeInfo add = findNodeContaining(root, "追加");
        if (add != null) {
            String label = nodeLabel(add);
            if (label.contains(String.valueOf(expected)) || label.contains("追加")) {
                int selected = selectedPhotoCount(root, label);
                if (selected >= expected) {
                    PostJob.setStatus(this, "選んだ写真を追加しています");
                    return clickNode(add);
                }
            }
        }

        List<AccessibilityNodeInfo> photos = photoNodes(root);
        boolean insideAlbum = findByTextOrDesc(root, "前に戻る") != null || !photos.isEmpty();
        AccessibilityNodeInfo album = findByTextOrDesc(root, "GcgOnlineX");
        if (!insideAlbum && album != null) {
            PostJob.setStatus(this, "GcgOnlineX の写真を開いています");
            return clickNode(album);
        }

        AccessibilityNodeInfo albums = findByTextOrDesc(root, "アルバム");
        if (!insideAlbum && albums != null) {
            PostJob.setStatus(this, "アルバムを開いています");
            return clickNode(albums);
        }

        int selected = selectedPhotoCount(root, add == null ? "" : nodeLabel(add));
        for (int i = 0; i < photos.size() && selected < expected; i++) {
            AccessibilityNodeInfo photo = photos.get(i);
            if (photo.isChecked() || photo.isSelected()) {
                continue;
            }
            if (clickNode(photo)) {
                selected++;
                PostJob.setStatus(this, "写真を選択しています " + selected + "/" + expected);
                return true;
            }
        }
        return false;
    }

    private int selectedPhotoCount(AccessibilityNodeInfo root, String addLabel) {
        if (addLabel != null) {
            java.util.regex.Matcher matcher = java.util.regex.Pattern.compile("(\\d+)").matcher(addLabel);
            if (matcher.find()) {
                return Integer.parseInt(matcher.group(1));
            }
        }
        int selected = 0;
        List<AccessibilityNodeInfo> photos = photoNodes(root);
        for (AccessibilityNodeInfo photo : photos) {
            if (photo.isChecked() || photo.isSelected()) {
                selected++;
            }
        }
        return selected;
    }

    private List<AccessibilityNodeInfo> photoNodes(AccessibilityNodeInfo root) {
        List<AccessibilityNodeInfo> photos = new ArrayList<AccessibilityNodeInfo>();
        collectPhotos(root, photos);
        return photos;
    }

    private void collectPhotos(AccessibilityNodeInfo node, List<AccessibilityNodeInfo> out) {
        if (node == null) {
            return;
        }
        String label = nodeLabel(node);
        if (label.contains("撮影した写真") || label.contains("gcg_battle_")) {
            out.add(node);
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            collectPhotos(node.getChild(i), out);
        }
    }

    private AccessibilityNodeInfo findNodeContaining(AccessibilityNodeInfo root, String value) {
        List<AccessibilityNodeInfo> found = new ArrayList<AccessibilityNodeInfo>();
        collectContains(root, value, found);
        return found.isEmpty() ? null : found.get(0);
    }

    private void collectContains(AccessibilityNodeInfo node, String value, List<AccessibilityNodeInfo> out) {
        if (node == null) {
            return;
        }
        if (nodeLabel(node).contains(value)) {
            out.add(node);
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            collectContains(node.getChild(i), value, out);
        }
    }

    private static String nodeLabel(AccessibilityNodeInfo node) {
        if (node == null) {
            return "";
        }
        CharSequence text = node.getText();
        CharSequence desc = node.getContentDescription();
        String left = text == null ? "" : text.toString();
        String right = desc == null ? "" : desc.toString();
        return left + " " + right;
    }

    private int countAttachedImages(AccessibilityNodeInfo root) {
        // 添付済みの説明だけを数える。ツールバーのアイコンは数えない
        return countAttachedLabels(root);
    }

    private int countAttachedLabels(AccessibilityNodeInfo node) {
        if (node == null) {
            return 0;
        }
        int count = 0;
        String label = nodeLabel(node);
        if (label.contains("を添付しました") || label.contains("枚の画像")) {
            count++;
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            count += countAttachedLabels(node.getChild(i));
        }
        return count;
    }

    private int countContains(AccessibilityNodeInfo node, String value) {
        if (node == null) {
            return 0;
        }
        int count = 0;
        CharSequence text = node.getText();
        CharSequence desc = node.getContentDescription();
        if ((text != null && text.toString().contains(value))
                || (desc != null && desc.toString().contains(value))) {
            count++;
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            count += countContains(node.getChild(i), value);
        }
        return count;
    }

    private AccessibilityNodeInfo findRightmost(AccessibilityNodeInfo root, String value) {
        List<AccessibilityNodeInfo> matches = findAllByTextOrDesc(root, value);
        AccessibilityNodeInfo best = null;
        int bestLeft = -1;
        for (AccessibilityNodeInfo node : matches) {
            android.graphics.Rect rect = new android.graphics.Rect();
            node.getBoundsInScreen(rect);
            if (rect.left >= bestLeft) {
                bestLeft = rect.left;
                best = node;
            }
        }
        return best;
    }

    private boolean findContains(AccessibilityNodeInfo root, String value) {
        return findContainsNode(root, value);
    }

    private boolean findContainsNode(AccessibilityNodeInfo node, String value) {
        if (node == null) {
            return false;
        }
        CharSequence text = node.getText();
        CharSequence desc = node.getContentDescription();
        if ((text != null && text.toString().contains(value))
                || (desc != null && desc.toString().contains(value))) {
            return true;
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            if (findContainsNode(node.getChild(i), value)) {
                return true;
            }
        }
        return false;
    }

    private AccessibilityNodeInfo findEditText(AccessibilityNodeInfo root) {
        List<AccessibilityNodeInfo> nodes = new ArrayList<AccessibilityNodeInfo>();
        collectByClass(root, "android.widget.EditText", nodes);
        if (!nodes.isEmpty()) {
            return nodes.get(0);
        }
        AccessibilityNodeInfo hint = findByTextOrDesc(root, "いまどうしてる？");
        if (hint != null) {
            return hint;
        }
        return findByTextOrDesc(root, "コメントを追加…");
    }

    private AccessibilityNodeInfo findHomeComposeButton(AccessibilityNodeInfo root) {
        // 投稿画面の「ポストする」と区別するため、ホームにいるときだけ押す
        if (findByTextOrDesc(root, "閉じる") != null || findEditText(root) != null) {
            return null;
        }
        if (findByTextOrDesc(root, "ホーム") == null && findByTextOrDesc(root, "おすすめ") == null) {
            return null;
        }
        // ホーム右下の「ポストする」。画面下側にあるものを優先する。
        List<AccessibilityNodeInfo> matches = findAllByTextOrDesc(root, "ポストする");
        AccessibilityNodeInfo best = null;
        int bestBottom = -1;
        for (AccessibilityNodeInfo node : matches) {
            android.graphics.Rect rect = new android.graphics.Rect();
            node.getBoundsInScreen(rect);
            if (rect.bottom > bestBottom) {
                bestBottom = rect.bottom;
                best = node;
            }
        }
        return best;
    }

    private AccessibilityNodeInfo findComposePostButton(AccessibilityNodeInfo root) {
        // 投稿画面右上の「ポストする」
        List<AccessibilityNodeInfo> matches = findAllByTextOrDesc(root, "ポストする");
        AccessibilityNodeInfo best = null;
        int bestTop = Integer.MAX_VALUE;
        for (AccessibilityNodeInfo node : matches) {
            android.graphics.Rect rect = new android.graphics.Rect();
            node.getBoundsInScreen(rect);
            if (rect.top < bestTop) {
                bestTop = rect.top;
                best = node;
            }
        }
        return best;
    }

    private String readComposerText(AccessibilityNodeInfo edit, AccessibilityNodeInfo root) {
        String current = edit.getText() == null ? "" : edit.getText().toString();
        if (current.indexOf('\n') >= 0 || current.length() > 40) {
            return current;
        }
        // ユーザー補助の取得だと1行目だけになることがある
        String found = findLongestTweetText(root, current);
        return found.length() > current.length() ? found : current;
    }

    private String findLongestTweetText(AccessibilityNodeInfo node, String fallback) {
        String best = fallback == null ? "" : fallback;
        if (node == null) {
            return best;
        }
        CharSequence text = node.getText();
        if (text != null && text.length() > best.length()) {
            best = text.toString();
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            String child = findLongestTweetText(node.getChild(i), best);
            if (child.length() > best.length()) {
                best = child;
            }
        }
        return best;
    }

    private boolean sameTweet(String current, String want) {
        if (current == null || want == null) {
            return false;
        }
        String left = current.replace("\r", "").trim();
        String right = want.replace("\r", "").trim();
        return left.equals(right) && left.length() <= 144;
    }

    private boolean setText(AccessibilityNodeInfo node, String text) {
        node.performAction(AccessibilityNodeInfo.ACTION_FOCUS);
        Bundle args = new Bundle();
        args.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text);
        return node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, args);
    }

    private boolean dismissHashtagSuggestion(AccessibilityNodeInfo root) {
        AccessibilityNodeInfo suggestion = findHashtagSuggestion(root);
        if (suggestion == null) {
            return false;
        }
        // キーボード表示中は候補の横を押しても閉じない
        if (isKeyboardVisible()) {
            return performGlobalAction(GLOBAL_ACTION_BACK);
        }
        android.graphics.Rect rect = new android.graphics.Rect();
        suggestion.getBoundsInScreen(rect);
        int x = Math.min(1000, Math.max(rect.right + 80, 860));
        int y = rect.centerY();
        return tap(x, y);
    }

    private boolean isKeyboardVisible() {
        try {
            java.util.List<android.view.accessibility.AccessibilityWindowInfo> windows = getWindows();
            if (windows == null) {
                return false;
            }
            for (android.view.accessibility.AccessibilityWindowInfo window : windows) {
                if (window != null
                        && window.getType() == android.view.accessibility.AccessibilityWindowInfo.TYPE_INPUT_METHOD) {
                    return true;
                }
            }
        } catch (Throwable ignored) {
        }
        return false;
    }

    private AccessibilityNodeInfo findHashtagSuggestion(AccessibilityNodeInfo node) {
        if (node == null) {
            return null;
        }
        CharSequence cls = node.getClassName();
        CharSequence text = node.getText();
        if (cls != null && "android.widget.TextView".contentEquals(cls)
                && text != null && text.toString().startsWith("#")
                && node.isVisibleToUser()) {
            return node;
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            AccessibilityNodeInfo found = findHashtagSuggestion(node.getChild(i));
            if (found != null) {
                return found;
            }
        }
        return null;
    }

    private boolean tap(int x, int y) {
        if (android.os.Build.VERSION.SDK_INT < 24) {
            return false;
        }
        android.graphics.Path path = new android.graphics.Path();
        path.moveTo(x, y);
        android.accessibilityservice.GestureDescription.StrokeDescription stroke =
                new android.accessibilityservice.GestureDescription.StrokeDescription(path, 0, 60);
        android.accessibilityservice.GestureDescription gesture =
                new android.accessibilityservice.GestureDescription.Builder().addStroke(stroke).build();
        return dispatchGesture(gesture, null, null);
    }

    private boolean pasteText(AccessibilityNodeInfo node, String current) {
        // 画像添付後は貼り付けで本文を入れる
        node.performAction(AccessibilityNodeInfo.ACTION_FOCUS);
        if (current != null && current.length() > 0) {
            Bundle select = new Bundle();
            select.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, 0);
            select.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, current.length());
            node.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, select);
        }
        return node.performAction(AccessibilityNodeInfo.ACTION_PASTE);
    }

    private boolean clickNode(AccessibilityNodeInfo node) {
        AccessibilityNodeInfo current = node;
        while (current != null) {
            if (current.isClickable()) {
                return current.performAction(AccessibilityNodeInfo.ACTION_CLICK);
            }
            current = current.getParent();
        }
        return node.performAction(AccessibilityNodeInfo.ACTION_CLICK);
    }

    private AccessibilityNodeInfo findByTextOrDesc(AccessibilityNodeInfo root, String value) {
        List<AccessibilityNodeInfo> all = findAllByTextOrDesc(root, value);
        return all.isEmpty() ? null : all.get(0);
    }

    private List<AccessibilityNodeInfo> findAllByTextOrDesc(AccessibilityNodeInfo root, String value) {
        List<AccessibilityNodeInfo> result = new ArrayList<AccessibilityNodeInfo>();
        collectByTextOrDesc(root, value, result);
        return result;
    }

    private void collectByTextOrDesc(AccessibilityNodeInfo node, String value, List<AccessibilityNodeInfo> out) {
        if (node == null) {
            return;
        }
        CharSequence text = node.getText();
        CharSequence desc = node.getContentDescription();
        if (value.equals(text == null ? null : text.toString())
                || value.equals(desc == null ? null : desc.toString())) {
            out.add(node);
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            collectByTextOrDesc(node.getChild(i), value, out);
        }
    }

    private void collectByClass(AccessibilityNodeInfo node, String className, List<AccessibilityNodeInfo> out) {
        if (node == null) {
            return;
        }
        CharSequence cls = node.getClassName();
        if (cls != null && className.contentEquals(cls) && node.isVisibleToUser()) {
            out.add(node);
        }
        for (int i = 0; i < node.getChildCount(); i++) {
            collectByClass(node.getChild(i), className, out);
        }
    }
}
