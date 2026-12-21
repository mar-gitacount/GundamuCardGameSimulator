package com.gcgonline.xtestpost;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Typeface;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * 本日の AutoBattle ログを集め、投稿文と結果画像を作る。
 */
final class TodayBattleCollector {
    private static final File GAME_FILES =
            new File("/storage/emulated/0/Android/data/com.DefaultCompany.GcgOnline/files");
    private static final File PUBLIC_ROOT = new File("/storage/emulated/0/GcgOnlineX");
    private static final Pattern SERIES_START = Pattern.compile(
            "^(\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2})\\s+series start limit:(\\S+)\\s+player:(.+?)\\s+enemy:(.+)$");
    private static final Pattern MATCH = Pattern.compile(
            "^(\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2})\\s+match (\\d+) winner:(\\w+)\\s+score PlayerAI (\\d+) - EnemyAI (\\d+)$");
    private static final Pattern SERIES_END = Pattern.compile(
            "^(\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2})\\s+series end\\s+(.+)$");

    private final Map<Integer, CardMeta> cards = new HashMap<Integer, CardMeta>();

    TodayBattleBundle collectAndRender(Context context) throws Exception {
        loadCardMaster();
        String day = new SimpleDateFormat("yyyyMMdd", Locale.JAPAN).format(new Date());
        String dateLabel = new SimpleDateFormat("yyyy-MM-dd", Locale.JAPAN).format(new Date());
        List<SeriesResult> seriesList = loadTodaySeries(day);
        if (seriesList.isEmpty()) {
            throw new IllegalStateException("本日の AutoBattle ログがありません");
        }

        File outDir = new File(context.getExternalCacheDir(), "today_post");
        if (outDir.exists()) {
            File[] old = outDir.listFiles();
            if (old != null) {
                for (File file : old) {
                    file.delete();
                }
            }
        }
        outDir.mkdirs();

        TodayBattleBundle bundle = new TodayBattleBundle();
        bundle.dateLabel = dateLabel;
        bundle.series.addAll(seriesList);
        bundle.tweetText = buildTweet(dateLabel, seriesList);

        // 1対戦につき1枚。VS詳細と戦歴をその対戦の画像にまとめる
        for (int i = 0; i < seriesList.size(); i++) {
            SeriesResult series = seriesList.get(i);
            DeckInfo player = loadDeck(series.playerDeck);
            DeckInfo enemy = loadDeck(series.enemyDeck);
            File vs = new File(outDir, "vs_" + (i + 1) + ".jpg");
            File history = new File(outDir, "history_" + (i + 1) + ".jpg");
            renderVs(series, player, enemy, vs);
            renderHistory(series, player, enemy, history);
            ArrayList<File> parts = new ArrayList<File>();
            parts.add(vs);
            parts.add(history);
            File seriesImage = new File(outDir, "series_" + (i + 1) + ".jpg");
            stitchImages(parts, seriesImage);
            bundle.imageFiles.add(seriesImage);
        }
        return bundle;
    }

    private List<SeriesResult> loadTodaySeries(String day) throws Exception {
        Map<String, File> todayFiles = new HashMap<String, File>();
        collectTodayLogs(new File(GAME_FILES, "AutoBattleLogs"), day, todayFiles);
        collectTodayLogs(new File(PUBLIC_ROOT, "AutoBattleLogs"), day, todayFiles);
        if (todayFiles.isEmpty()) {
            throw new IllegalStateException("本日の AutoBattle ログがありません。すべてのファイルへのアクセスを許可してください");
        }

        List<File> today = new ArrayList<File>(todayFiles.values());
        java.util.Collections.sort(today, new java.util.Comparator<File>() {
            @Override
            public int compare(File a, File b) {
                return a.getName().compareTo(b.getName());
            }
        });
        List<SeriesResult> result = new ArrayList<SeriesResult>();
        for (File file : today) {
            result.add(parseLog(file));
        }
        return result;
    }

    /** ゲーム保存先と公開コピーの両方から、本日のログをファイル名で集める。 */
    private void collectTodayLogs(File logDir, String day, Map<String, File> out) {
        File[] files = listLogFiles(logDir);
        if (files == null) {
            return;
        }
        for (File file : files) {
            if (file == null || !file.isFile()) {
                continue;
            }
            String name = file.getName();
            if (name.startsWith("autobattle_" + day) && name.endsWith(".txt") && !out.containsKey(name)) {
                out.put(name, file);
            }
        }
    }

    private File[] listLogFiles(File logDir) {
        if (logDir == null) {
            return null;
        }
        File[] files = logDir.listFiles();
        if (files != null) {
            return files;
        }
        String[] names = logDir.list();
        if (names == null) {
            return null;
        }
        File[] resolved = new File[names.length];
        for (int i = 0; i < names.length; i++) {
            resolved[i] = new File(logDir, names[i]);
        }
        return resolved;
    }

    private SeriesResult parseLog(File file) throws Exception {
        SeriesResult series = null;
        BufferedReader reader = new BufferedReader(
                new InputStreamReader(new FileInputStream(file), StandardCharsets.UTF_8));
        try {
            String line;
            while ((line = reader.readLine()) != null) {
                line = line.trim().replace("\uFEFF", "");
                if (line.isEmpty()) {
                    continue;
                }
                Matcher start = SERIES_START.matcher(line);
                if (start.matches()) {
                    series = new SeriesResult();
                    series.logFile = file;
                    series.startedAt = start.group(1);
                    series.limit = start.group(2);
                    series.playerDeck = resolveDeckFile(start.group(3).trim());
                    series.enemyDeck = resolveDeckFile(start.group(4).trim());
                    continue;
                }
                if (series == null) {
                    continue;
                }
                Matcher match = MATCH.matcher(line);
                if (match.matches()) {
                    MatchResult item = new MatchResult();
                    item.index = Integer.parseInt(match.group(2));
                    item.winner = match.group(3);
                    item.playerWins = Integer.parseInt(match.group(4));
                    item.enemyWins = Integer.parseInt(match.group(5));
                    series.matches.add(item);
                    series.playerWins = item.playerWins;
                    series.enemyWins = item.enemyWins;
                    continue;
                }
                Matcher end = SERIES_END.matcher(line);
                if (end.matches()) {
                    series.endedAt = end.group(1);
                    series.summary = end.group(2).trim();
                }
            }
        } finally {
            reader.close();
        }
        if (series == null) {
            throw new IllegalStateException("series start がありません: " + file.getName());
        }
        return series;
    }

    private void loadCardMaster() throws Exception {
        File master = readableFile(new File(GAME_FILES, "card_master.json"));
        if (master == null) {
            master = readableFile(new File(PUBLIC_ROOT, "card_master.json"));
        }
        if (master == null) {
            throw new IllegalStateException("card_master.json が見つかりません");
        }
        String json = readAll(master);
        JSONArray array = new JSONObject(json).getJSONArray("cards");
        for (int i = 0; i < array.length(); i++) {
            JSONObject obj = array.getJSONObject(i);
            CardMeta meta = new CardMeta();
            meta.id = obj.optInt("id");
            meta.name = obj.optString("cardName", String.valueOf(meta.id));
            meta.imageName = obj.optString("imageName", "");
            cards.put(meta.id, meta);
        }
    }

    private DeckInfo loadDeck(File path) throws Exception {
        DeckInfo deck = new DeckInfo();
        deck.path = path;
        deck.title = path == null ? "Unknown" : path.getName().replace(".json", "");
        File readable = readableFile(path);
        if (readable == null) {
            return deck;
        }
        deck.path = readable;
        JSONObject obj = new JSONObject(readAll(readable));
        String title = obj.optString("title", "").trim();
        deck.thumbnailId = obj.optInt("thumbnailId", 0);
        JSONArray slots = obj.optJSONArray("cards");
        if (slots != null) {
            for (int i = 0; i < slots.length(); i++) {
                JSONObject slotObj = slots.getJSONObject(i);
                int id = slotObj.optInt("id");
                int count = slotObj.optInt("count");
                if (id <= 0 || count <= 0) {
                    continue;
                }
                DeckCardSlot slot = new DeckCardSlot();
                slot.cardId = id;
                slot.count = count;
                slot.name = cardName(id);
                slot.imageFile = findCardImage(id);
                deck.cards.add(slot);
            }
        }
        if (deck.thumbnailId <= 0 && !deck.cards.isEmpty()) {
            deck.thumbnailId = deck.cards.get(0).cardId;
        }
        deck.thumbnailFile = findCardImage(deck.thumbnailId);
        if (title.isEmpty()) {
            deck.title = cardName(deck.thumbnailId);
        } else {
            deck.title = title;
        }
        return deck;
    }

    private String cardName(int id) {
        CardMeta meta = cards.get(id);
        return meta == null ? String.valueOf(id) : meta.name;
    }

    private File findCardImage(int id) {
        CardMeta meta = cards.get(id);
        String imageName = meta == null ? "" : meta.imageName;
        File[] dirs = new File[] {
                new File(PUBLIC_ROOT, "Images"),
                new File(GAME_FILES, "Images")
        };
        for (File dir : dirs) {
            File[] files = dir.listFiles();
            if (files == null) {
                continue;
            }
            for (File file : files) {
                String name = file.getName();
                String stem = name.contains(".") ? name.substring(0, name.lastIndexOf('.')) : name;
                if (!imageName.isEmpty() && (stem.equals(imageName) || name.startsWith(imageName))) {
                    return file;
                }
                if (name.startsWith(id + "_")) {
                    return file;
                }
            }
        }
        return null;
    }

    private String buildTweet(String dateLabel, List<SeriesResult> seriesList) throws Exception {
        int matches = 0;
        int playerWins = 0;
        int enemyWins = 0;
        ArrayList<String> seriesLines = new ArrayList<String>();
        for (int i = 0; i < seriesList.size(); i++) {
            SeriesResult series = seriesList.get(i);
            DeckInfo player = loadDeck(series.playerDeck);
            DeckInfo enemy = loadDeck(series.enemyDeck);
            seriesLines.add((i + 1) + ") " + shorten(player.title, 16)
                    + " vs " + shorten(enemy.title, 16)
                    + " " + series.playerWins + "-" + series.enemyWins);
            matches += series.matches.size();
            playerWins += series.playerWins;
            enemyWins += series.enemyWins;
        }

        String footer = "詳細は画像\n#GundamCardGame #AutoBattle";
        String header = "本日のAI対戦結果 " + dateLabel + "\n"
                + "合計 " + matches + "試合 PlayerAI " + playerWins + "-" + enemyWins + "\n";

        StringBuilder sb = new StringBuilder();
        sb.append(header);
        for (int i = 0; i < seriesLines.size(); i++) {
            String next = sb.toString() + seriesLines.get(i) + "\n" + footer;
            if (next.length() > TWEET_LIMIT) {
                break;
            }
            sb.append(seriesLines.get(i)).append("\n");
        }
        sb.append(footer);
        return fitTweet(sb.toString());
    }

    private static final int TWEET_LIMIT = 144;

    private static String shorten(String text, int max) {
        if (text == null) {
            return "";
        }
        String value = text.trim();
        if (value.length() <= max) {
            return value;
        }
        return value.substring(0, Math.max(1, max - 1)) + "…";
    }

    /** X の投稿上限に収める。 */
    static String fitTweet(String text) {
        if (text == null) {
            return "";
        }
        if (text.length() <= TWEET_LIMIT) {
            return text;
        }
        return text.substring(0, TWEET_LIMIT - 1) + "…";
    }

    private void renderTodaySummary(List<SeriesResult> seriesList, String dateLabel, File out) throws Exception {
        int width = 1080;
        int height = 280 + seriesList.size() * 150;
        Bitmap bmp = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(bmp);
        canvas.drawColor(Color.rgb(12, 16, 28));
        Paint title = textPaint(48, true, Color.WHITE);
        Paint body = textPaint(32, false, Color.rgb(220, 228, 240));
        Paint small = textPaint(26, false, Color.rgb(170, 185, 210));
        canvas.drawText("TODAY AUTO BATTLE", 48, 80, title);
        canvas.drawText(dateLabel, 48, 130, small);
        int y = 190;
        for (int i = 0; i < seriesList.size(); i++) {
            SeriesResult series = seriesList.get(i);
            DeckInfo player = loadDeck(series.playerDeck);
            DeckInfo enemy = loadDeck(series.enemyDeck);
            Paint box = new Paint();
            box.setColor(Color.rgb(24, 32, 52));
            canvas.drawRoundRect(new RectF(36, y, width - 36, y + 130), 20, 20, box);
            canvas.drawText((i + 1) + ". " + player.title + " vs " + enemy.title, 60, y + 50, body);
            canvas.drawText("PlayerAI " + series.playerWins + " - " + series.enemyWins + " EnemyAI", 60, y + 98, small);
            y += 150;
        }
        saveJpeg(bmp, out);
        bmp.recycle();
    }

    private void renderVs(SeriesResult series, DeckInfo player, DeckInfo enemy, File out) throws Exception {
        int width = 1080;
        int thumbW = 220;
        int thumbH = 300;
        int panelW = 500;
        Bitmap playerPanel = renderDeckPanel(player, panelW);
        Bitmap enemyPanel = renderDeckPanel(enemy, panelW);
        int detailH = Math.max(playerPanel.getHeight(), enemyPanel.getHeight());
        int height = 520 + detailH + 120;
        Bitmap bmp = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(bmp);
        canvas.drawColor(Color.rgb(12, 16, 28));

        Paint title = textPaint(44, true, Color.WHITE);
        Paint sub = textPaint(26, false, Color.rgb(180, 195, 220));
        Paint name = textPaint(30, true, Color.WHITE);
        Paint vs = textPaint(56, true, Color.rgb(255, 220, 90));
        drawCentered(canvas, "AUTO BATTLE", width / 2f, 56, title);
        drawCentered(canvas, "Series · " + series.matches.size() + " match(es)", width / 2f, 100, sub);
        drawCentered(canvas, "Player AI", width / 4f, 140, sub);
        drawCentered(canvas, "Enemy AI", width * 3 / 4f, 140, sub);

        drawThumb(canvas, player.thumbnailFile, player.title, width / 4 - thumbW / 2, 160, thumbW, thumbH, Color.rgb(70, 140, 255));
        drawThumb(canvas, enemy.thumbnailFile, enemy.title, width * 3 / 4 - thumbW / 2, 160, thumbW, thumbH, Color.rgb(255, 90, 110));
        drawCentered(canvas, "VS", width / 2f, 320, vs);
        drawCentered(canvas, player.title, width / 4f, 490, name);
        drawCentered(canvas, enemy.title, width * 3 / 4f, 490, name);

        canvas.drawBitmap(playerPanel, width / 4f - panelW / 2f, 520, null);
        canvas.drawBitmap(enemyPanel, width * 3 / 4f - panelW / 2f, 520, null);

        Paint score = textPaint(48, true, Color.WHITE);
        drawCentered(canvas, series.playerWins + "  -  " + series.enemyWins, width / 2f, height - 50, score);
        saveJpeg(bmp, out);
        playerPanel.recycle();
        enemyPanel.recycle();
        bmp.recycle();
    }

    private Bitmap renderDeckPanel(DeckInfo deck, int panelW) {
        int cols = 4;
        int cellW = 108;
        int cellH = 144;
        int gap = 8;
        int rows = Math.max(1, (deck.cards.size() + cols - 1) / cols);
        int height = 48 + rows * cellH + Math.max(0, rows - 1) * gap + 12;
        Bitmap panel = Bitmap.createBitmap(panelW, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(panel);
        Paint bg = new Paint();
        bg.setColor(Color.rgb(16, 20, 32));
        canvas.drawRoundRect(new RectF(0, 0, panelW, height), 16, 16, bg);
        Paint header = textPaint(24, true, Color.WHITE);
        canvas.drawText("Deck total: " + deck.totalCards() + " cards", 16, 32, header);

        int gridW = cols * cellW + (cols - 1) * gap;
        int x0 = Math.max(8, (panelW - gridW) / 2);
        for (int i = 0; i < deck.cards.size(); i++) {
            DeckCardSlot slot = deck.cards.get(i);
            int r = i / cols;
            int c = i % cols;
            int x = x0 + c * (cellW + gap);
            int y = 48 + r * (cellH + gap);
            drawThumb(canvas, slot.imageFile, slot.name, x, y, cellW, cellH, Color.rgb(40, 48, 64));
            Paint badge = new Paint(Paint.ANTI_ALIAS_FLAG);
            badge.setColor(Color.rgb(10, 10, 14));
            float cx = x + cellW - 18;
            float cy = y + 18;
            canvas.drawCircle(cx, cy, 16, badge);
            Paint count = textPaint(20, true, Color.WHITE);
            String text = String.valueOf(slot.count);
            canvas.drawText(text, cx - count.measureText(text) / 2f, cy + 7, count);
        }
        return panel;
    }

    private void renderHistory(SeriesResult series, DeckInfo player, DeckInfo enemy, File out) throws Exception {
        int width = 1080;
        int rows = Math.max(1, series.matches.size());
        int height = 240 + rows * 70 + 80;
        Bitmap bmp = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(bmp);
        canvas.drawColor(Color.rgb(12, 16, 28));
        Paint title = textPaint(42, true, Color.WHITE);
        Paint body = textPaint(28, false, Color.rgb(230, 235, 245));
        Paint small = textPaint(24, false, Color.rgb(170, 185, 210));
        drawCentered(canvas, "MATCH HISTORY", width / 2f, 60, title);
        drawCentered(canvas, player.title + " vs " + enemy.title, width / 2f, 110, body);
        drawCentered(canvas, "Final PlayerAI " + series.playerWins + " - " + series.enemyWins + " EnemyAI", width / 2f, 155, small);
        int y = 200;
        if (series.matches.isEmpty()) {
            drawCentered(canvas, "試合結果なし", width / 2f, y + 30, body);
        } else {
            for (MatchResult match : series.matches) {
                Paint box = new Paint();
                box.setColor("PlayerAI".equals(match.winner) ? Color.rgb(28, 42, 70) : Color.rgb(70, 28, 40));
                canvas.drawRoundRect(new RectF(40, y, width - 40, y + 58), 14, 14, box);
                canvas.drawText("Match " + match.index, 60, y + 38, body);
                String mid = "PlayerAI".equals(match.winner) ? "PlayerAI WIN" : "EnemyAI WIN";
                drawCentered(canvas, mid, width / 2f, y + 38, body);
                String score = match.playerWins + "-" + match.enemyWins;
                canvas.drawText(score, width - 60 - body.measureText(score), y + 38, body);
                y += 70;
            }
        }
        saveJpeg(bmp, out);
        bmp.recycle();
    }

    private void drawThumb(Canvas canvas, File image, String label, int x, int y, int w, int h, int border) {
        Paint frame = new Paint();
        frame.setColor(border);
        canvas.drawRoundRect(new RectF(x - 4, y - 4, x + w + 4, y + h + 4), 12, 12, frame);
        Bitmap src = image != null && image.isFile() ? BitmapFactory.decodeFile(image.getAbsolutePath()) : null;
        if (src != null) {
            Rect srcRect = centerCrop(src.getWidth(), src.getHeight(), w, h);
            canvas.drawBitmap(src, srcRect, new Rect(x, y, x + w, y + h), null);
            src.recycle();
        } else {
            Paint fill = new Paint();
            fill.setColor(Color.rgb(40, 48, 64));
            canvas.drawRect(x, y, x + w, y + h, fill);
            Paint text = textPaint(18, false, Color.LTGRAY);
            String shortLabel = label == null ? "?" : label;
            if (shortLabel.length() > 10) {
                shortLabel = shortLabel.substring(0, 10);
            }
            canvas.drawText(shortLabel, x + 8, y + h / 2f, text);
        }
    }

    private static Rect centerCrop(int sw, int sh, int tw, int th) {
        float scale = Math.max(tw / (float) sw, th / (float) sh);
        int nw = Math.round(sw * scale);
        int nh = Math.round(sh * scale);
        int left = Math.max(0, (nw - tw) / 2);
        int top = Math.max(0, (nh - th) / 2);
        // convert back to source coords
        int srcLeft = Math.round(left / scale);
        int srcTop = Math.round(top / scale);
        int srcRight = Math.min(sw, Math.round((left + tw) / scale));
        int srcBottom = Math.min(sh, Math.round((top + th) / scale));
        return new Rect(srcLeft, srcTop, srcRight, srcBottom);
    }

    private static Paint textPaint(float size, boolean bold, int color) {
        Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        paint.setTextSize(size);
        paint.setColor(color);
        paint.setTypeface(bold ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
        return paint;
    }

    private static void drawCentered(Canvas canvas, String text, float cx, float cy, Paint paint) {
        canvas.drawText(text, cx - paint.measureText(text) / 2f, cy, paint);
    }

    private static void stitchImages(List<File> parts, File out) throws Exception {
        if (parts == null || parts.isEmpty()) {
            throw new IllegalStateException("投稿画像の結合に失敗しました");
        }
        ArrayList<Bitmap> bitmaps = new ArrayList<Bitmap>();
        int width = 0;
        int height = 0;
        int gap = 16;
        for (int i = 0; i < parts.size(); i++) {
            Bitmap bmp = BitmapFactory.decodeFile(parts.get(i).getAbsolutePath());
            if (bmp == null) {
                throw new IllegalStateException("投稿画像の結合に失敗しました");
            }
            bitmaps.add(bmp);
            width = Math.max(width, bmp.getWidth());
            height += bmp.getHeight();
            if (i > 0) {
                height += gap;
            }
        }
        Bitmap combined = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(combined);
        canvas.drawColor(Color.rgb(12, 16, 28));
        int y = 0;
        for (int i = 0; i < bitmaps.size(); i++) {
            Bitmap bmp = bitmaps.get(i);
            canvas.drawBitmap(bmp, (width - bmp.getWidth()) / 2f, y, null);
            y += bmp.getHeight() + gap;
            bmp.recycle();
        }
        saveJpeg(combined, out);
        combined.recycle();
    }

    private static void saveJpeg(Bitmap bmp, File out) throws Exception {
        FileOutputStream fos = new FileOutputStream(out);
        bmp.compress(Bitmap.CompressFormat.JPEG, 92, fos);
        fos.close();
    }

    private File resolveDeckFile(String rawPath) {
        File original = new File(rawPath);
        if (readableFile(original) != null) {
            return original;
        }
        File fallback = new File(new File(PUBLIC_ROOT, "Decks"), original.getName());
        if (readableFile(fallback) != null) {
            return fallback;
        }
        File gameCopy = new File(GAME_FILES, original.getName());
        if (readableFile(gameCopy) != null) {
            return gameCopy;
        }
        return original;
    }

    private static File readableFile(File file) {
        if (file == null) {
            return null;
        }
        try {
            if (!file.isFile()) {
                return null;
            }
            FileInputStream in = new FileInputStream(file);
            in.close();
            return file;
        } catch (Exception ignored) {
            return null;
        }
    }

    private static String readAll(File file) throws Exception {
        FileInputStream in = new FileInputStream(file);
        byte[] buf = new byte[(int) file.length()];
        int off = 0;
        while (off < buf.length) {
            int n = in.read(buf, off, buf.length - off);
            if (n < 0) {
                break;
            }
            off += n;
        }
        in.close();
        String text = new String(buf, 0, off, StandardCharsets.UTF_8);
        if (text.startsWith("\uFEFF")) {
            text = text.substring(1);
        }
        return text;
    }

    private static final class CardMeta {
        int id;
        String name;
        String imageName;
    }
}
