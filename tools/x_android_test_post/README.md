# X 投稿（Android）

Android の X アプリを操作して投稿します。

## APK

`D:\game\My project\tools\x_android_test_post\dist\XTestPost.apk`

## 初回設定

1. APK を入れる
2. ユーザー補助で **X Test Post 自動操作** をオン
3. **すべてのファイルへのアクセス** を許可
4. カード画像を `/sdcard/GcgOnlineX/Images/` に置く

## オート対戦

1. GCG Online でデッキに星を付ける（2つ以上）
2. アプリの **オート対戦** で 1 / 5 / 15 / 20 を選ぶ
3. **対戦** を押す

GCG Online が起動し、星付きデッキ同士が AI 対戦します。同じデッキ同士は対戦しません。星付きが3つ以上あるときは、異なるデッキの組み合わせを順に対戦します。

対戦開始は GCG Online の起動 Extra で渡します。補助のジョブファイルは書ける場所へ置きます。

`/storage/emulated/0/Download/GcgOnlineX_AutoBattleJob.json`

星機能とジョブ読込が入った GCG Online が端末に必要です。

## 本日の対戦結果を投稿

アプリの **本日の対戦結果を投稿** を押します。

投稿内容:

- 本文は「本日の対戦結果」、日時、ハッシュタグだけ（144文字以内）
- 対戦カードと戦歴は画像に載せ、1対戦につき1枚を添付します

対戦画像は `Pictures/GcgOnlineX` に保存し、X の投稿画面から1対戦1枚ずつ添付します。X は1投稿あたり画像4枚までです。対戦が5件以上あるときは、4枚ずつ分けて投稿します。画像が足りない状態では投稿しません。

ログの場所:

- ゲーム本体: `/storage/emulated/0/Android/data/com.DefaultCompany.GcgOnline/files/AutoBattleLogs/`
- 投稿アプリが読む公開コピー: `/storage/emulated/0/GcgOnlineX/AutoBattleLogs/`

この端末では投稿アプリがゲーム専用フォルダを一覧できないため、公開コピー側の本日ログをすべて投稿します。
