package com.gcgonline.xtestpost;

import java.io.File;
import java.util.ArrayList;
import java.util.List;

final class MatchResult {
    int index;
    String winner;
    int playerWins;
    int enemyWins;
}

final class SeriesResult {
    File logFile;
    String startedAt = "";
    String endedAt = "";
    String limit = "";
    String summary = "";
    File playerDeck;
    File enemyDeck;
    int playerWins;
    int enemyWins;
    final List<MatchResult> matches = new ArrayList<MatchResult>();
}

final class DeckCardSlot {
    int cardId;
    int count;
    String name;
    File imageFile;
}

final class DeckInfo {
    File path;
    String title = "";
    int thumbnailId;
    File thumbnailFile;
    final List<DeckCardSlot> cards = new ArrayList<DeckCardSlot>();

    int totalCards() {
        int total = 0;
        for (DeckCardSlot slot : cards) {
            total += Math.max(0, slot.count);
        }
        return total;
    }
}

final class TodayBattleBundle {
    String dateLabel;
    String tweetText;
    final List<SeriesResult> series = new ArrayList<SeriesResult>();
    final List<File> imageFiles = new ArrayList<File>();
}
