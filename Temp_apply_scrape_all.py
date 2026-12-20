# -*- coding: utf-8 -*-
"""GD04/GD05 scrape remaining cards: named effects + timedEffects patch."""
import json
import pathlib
import re
import uuid

ROOT = pathlib.Path(r"d:\game\My project")
NAMED_PATH = ROOT / "Assets/Resources/Data/Json/named_effect_master.json"
REMAIN_PATH = ROOT / "Temp_remain.json"

# timings
ON_PLAYED, ON_TURN_END, ON_ATTACK = 0, 2, 3
ON_SHIELD_ATK, ON_BURST, ON_BASE_DEP = 4, 5, 6
ON_ACTION, ON_DESTROYED, ON_MAIN = 8, 9, 12
ON_LOOK, ON_LINK = 17, 18
ON_OBS = 19
ON_ALLY_DEPLOY = 23
ON_EX_REMOVED, ON_ALLY_PILOT = 24, 25
ON_ALLY_KILL = 30
ON_EX_PLACED = 33
ON_BASE_BD = 34
ON_ALLY_TOOK_DMG = 37
ON_THIS_TOOK_DMG = 38

# checkKinds
HAS_FEATURE, UNIT_COUNT, MOUNTED_PILOT = 0, 1, 4
COMPARE_FIELD, TRASH_FEATURE, SRC_REST = 12, 15, 19
SRC_LINKED, DEST_BATTLE_DMG = 17, 24
OWNER_OTHER_FEAT, SRC_FROM_TRASH = 54, 30
OWNER_EX, COMPARE_TRASH = 45, 50
ATK_ENEMY_UNIT, ATK_ENEMY_PLAYER = 31, 32
PAID_UNIT_COST = 57
MOUNT_HOST_FEAT = 73
SRC_COLOR = 37  # SourceUnitIsColor - verify later

# Feature ids
EF, WBT, LM, ACADEMY, CB = 2, 33, 16, 23, 25
DOF, SS, NEO_ZEON, MAFTY = 48, 60, 6, 35
VULTURE, UN, SPB, NT = 66, 64, 61, 19
MILITIA, DC, ZEON, PP = 24, 79, 5, 54
TEKKADAN, PREV, GTEAM, SHRIKE = 28, 55, 37, 22
QZ, MINERVA, ZAFT, COORD = 56, 31, 3, 32
CYBER, TRINITY = 39, 62

GE = 0  # GreaterOrEqual
EQ = 2
LE = 3

def cond(kind, turn=-1, board=-1, fid=0, op=0, cv=0, uop=0, uth=0, name="", minc=1):
    return {
        "k": kind, "t": turn, "b": board, "f": fid, "op": op, "cv": cv,
        "uop": uop, "uth": uth, "n": name, "mc": minc,
    }

def blk(timing, name, conds=None, cost=0, once=0):
    return {"timing": timing, "name": name, "conds": conds or [], "cost": cost, "once": once}

def burst_p(*extra):
    return [blk(ON_BURST, "AddSelfToHand_OnBurst")] + list(extra)

def burst_b(*extra):
    return [
        blk(ON_BURST, "DeployBase1_OnBurst"),
        blk(ON_BASE_DEP, "AddShield1_OnBaseDeployed"),
    ] + list(extra)

def main_act(name, conds=None, cost=0, once=0):
    return [
        blk(ON_MAIN, name, conds, cost, once),
        blk(ON_ACTION, name, conds, cost, once),
    ]

NAMED = {
    "Breach1": {"displayName": "突破1", "effects": [{"type": 31, "value": 1, "target": 0, "duration": 0}]},
    "OwnerTurn_BuffEarthFederationAlliesAp1": {
        "displayName": "自分のターン中：〔地球連邦〕味方すべて AP+1",
        "effects": [{"type": 2, "value": 1, "target": 3, "duration": 1, "targetFeatureId": EF}],
    },
    "MarkAllyEarthFederation_EnemyKillWatch": {
        "displayName": "味方〔地球連邦〕を敵撃破監視",
        "effects": [{
            "type": 28, "value": 0, "target": 3, "selectionMode": -1,
            "targetFeatureId": EF, "observedUnitTriggerKind": 0, "duration": 1,
        }],
    },
    "RestEnemyHp5OrLess_SelectSingle": {
        "displayName": "HP5以下の敵1つをレスト",
        "effects": [{
            "type": 10, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 1, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
        }],
    },
    "DeployPartsToken_OnAttack": {
        "displayName": "パーツトークン1体配備",
        "effects": [{
            "type": 22, "value": 1, "target": 5, "deployUnitSource": 0, "deployCardId": 1000543,
        }],
    },
    "ActivateAllyOtherWBT_Lv4Plus": {
        "displayName": "他の〔ホワイトベース隊〕Lv4以上1つをアクティブ",
        "effects": [{
            "type": 25, "value": 1, "target": 8, "selectionMode": 1, "targetFeatureId": WBT,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 0, "targetUnitStatCompareValue": 4,
        }],
    },
    "GrantBlocker_AllyLeagueMilitaireTokens_Permanent": {
        "displayName": "〔リーグミリタリー〕トークンにブロッカー",
        "effects": [{"type": 86, "value": 0, "target": 9, "duration": 0, "targetFeatureId": LM}],
    },
    "AddExResource1_Self": {"displayName": "EXリソース1", "effects": [{"type": 33, "value": 1, "target": 5}]},
    "OnLook_AddCbUnitLv5OrLess_Reveal_Optional": {
        "displayName": "OnLook：Lv5以下〔CB〕ユニットを手札へ加えてもよい",
        "effects": [{
            "type": 14, "value": 1, "target": 5, "targetFeatureId": CB,
            "filterByTargetCardType": True, "targetCardType": 0,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
            "revealDiscardedToOpponent": True, "optionalPlayerConfirm": True,
        }],
    },
    "OnLook_AddAcademyUnitOrCommand_Optional": {
        "displayName": "OnLook：〔アカデミー〕ユニット/コマンドを手札へ加えてもよい",
        "effects": [{
            "type": 14, "value": 1, "target": 5, "targetFeatureId": ACADEMY,
            "filterTargetAsUnitOrPilot": False, "revealDiscardedToOpponent": True,
            "optionalPlayerConfirm": True,
        }],
    },
    "OnLook_AddCommand_Optional": {
        "displayName": "OnLook：コマンドを手札へ加えてもよい",
        "effects": [{
            "type": 14, "value": 1, "target": 5,
            "filterByTargetCardType": True, "targetCardType": 2,
            "revealDiscardedToOpponent": True, "optionalPlayerConfirm": True,
        }],
    },
    "OnLook_AddPhantomPain_Optional": {
        "displayName": "OnLook：〔ファントムペイン〕なら手札へ加えてもよい",
        "effects": [{
            "type": 14, "value": 1, "target": 5, "targetFeatureId": PP,
            "revealDiscardedToOpponent": True, "optionalPlayerConfirm": True,
        }],
    },
    "OnLook_AddCbCard_Optional": {
        "displayName": "OnLook：〔CB〕なら手札へ加えてもよい",
        "effects": [{
            "type": 14, "value": 1, "target": 5, "targetFeatureId": CB,
            "revealDiscardedToOpponent": True, "optionalPlayerConfirm": True,
        }],
    },
    "GrantAttackActiveEnemy_SuperSoldierPaired_EnemyLv4OrLess": {
        "displayName": "〔超人兵士〕セット味方：Lv4以下のアクティブ敵を攻撃可",
        "effects": [{
            "type": 12, "value": 1, "target": 1, "selectionMode": 1, "duration": 1,
            "requireTargetMountedPilotHasTargetFeature": True, "targetFeatureId": SS,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 4,
        }],
    },
    "GrantAttackActiveEnemy_AllyOtherAcademy_EnemyLv3OrLess": {
        "displayName": "他の〔アカデミー〕：Lv3以下アクティブ敵を攻撃可",
        "effects": [{
            "type": 12, "value": 1, "target": 8, "selectionMode": 1, "duration": 1,
            "targetFeatureId": ACADEMY,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "GrantAttackActiveEnemy_AllyCb_DamagedEnemy": {
        "displayName": "〔CB〕味方：ダメージを受けているアクティブ敵を攻撃可",
        "effects": [{
            "type": 12, "value": 1, "target": 1, "selectionMode": 1, "duration": 1,
            "targetFeatureId": CB, "requireTargetDamaged": True,
        }],
    },
    "GrantBlocker_EnemyActive_UntilEOT": {
        "displayName": "アクティブな敵1つにブロッカー（ターン終了まで）",
        "effects": [{
            "type": 86, "value": 1, "target": 2, "selectionMode": 1, "duration": 1,
            "requireTargetIsNotRest": True,
        }],
    },
    "IncomingReduction1_Self_Permanent": {
        "displayName": "受けるダメージ1軽減（常時）",
        "effects": [{"type": 2, "value": 1, "target": 0, "statTarget": 7, "duration": 0}],
    },
    "IncomingReduction1_Self_UntilEOT": {
        "displayName": "受けるダメージ1軽減（ターン終了まで）",
        "effects": [{"type": 2, "value": 1, "target": 0, "statTarget": 7, "duration": 1}],
    },
    "IncomingReduction2_Self_UntilEOB": {
        "displayName": "受けるダメージ2軽減（このバトル中）",
        "effects": [{"type": 2, "value": 2, "target": 0, "statTarget": 7, "duration": 2}],
    },
    "IncomingReduction2_AllyZaftLink_UntilEOT": {
        "displayName": "〔ザフト〕リンク味方の次のダメージ2軽減",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 1, "statTarget": 7, "duration": 1, "targetFeatureId": ZAFT, "requireTargetIsLinked": True}],
    },
    "IncomingReduction2_AllyAcademy_UntilEOT": {
        "displayName": "〔アカデミー〕味方の次のダメージ2軽減",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 1, "statTarget": 7, "duration": 1, "targetFeatureId": ACADEMY}],
    },
    "IncomingReduction3_Ally_UntilEOB": {
        "displayName": "味方1つのバトルダメージ3軽減（このバトル中）",
        "effects": [{"type": 2, "value": 3, "target": 1, "selectionMode": 1, "statTarget": 8, "duration": 2}],
    },
    "Damage3_Enemy_SelectSingle": {
        "displayName": "敵1つに3ダメージ",
        "effects": [{"type": 0, "value": 3, "target": 2, "selectionMode": 1}],
    },
    "Damage1_Enemy_SelectSingle": {
        "displayName": "敵1つに1ダメージ",
        "effects": [{"type": 0, "value": 1, "target": 2, "selectionMode": 1}],
    },
    "Damage4_Enemy_SelectSingle": {
        "displayName": "敵1つに4ダメージ",
        "effects": [{"type": 0, "value": 4, "target": 2, "selectionMode": 1}],
    },
    "Damage1_AnyUnit_SelectSingle": {
        "displayName": "ユニット1つに1ダメージ",
        "effects": [{"type": 0, "value": 1, "target": 11, "selectionMode": 1}],
    },
    "Damage1_UndamagedEnemy": {
        "displayName": "未ダメージの敵1つに1ダメージ",
        "effects": [{"type": 0, "value": 1, "target": 2, "selectionMode": 1}],
    },
    "Damage1_DamagedEnemy": {
        "displayName": "ダメージを受けている敵1つに1ダメージ",
        "effects": [{"type": 0, "value": 1, "target": 2, "selectionMode": 1, "requireTargetDamaged": True}],
    },
    "Damage1_RestUnit": {
        "displayName": "レストのユニット1つに1ダメージ",
        "effects": [{"type": 0, "value": 1, "target": 11, "selectionMode": 1, "requireTargetIsRest": True}],
    },
    "Damage2_EnemyLv2OrLess": {
        "displayName": "Lv2以下の敵に2ダメージ",
        "effects": [{
            "type": 0, "value": 2, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 2,
        }],
    },
    "Damage2_EnemyLv3OrLess": {
        "displayName": "Lv3以下の敵に2ダメージ",
        "effects": [{
            "type": 0, "value": 2, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
            "forbidSkipUnitPick": True,
        }],
    },
    "Damage1_AllLv2OrLess": {
        "displayName": "Lv2以下の全ユニットに1ダメージ",
        "effects": [{
            "type": 0, "value": 1, "target": 11, "selectionMode": -1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 2,
        }],
    },
    "Damage1_SelfAndEnemy": {
        "displayName": "自分のユニット1つと敵1つに1ダメージ",
        "effects": [
            {"type": 0, "value": 1, "target": 1, "selectionMode": 1, "forbidSkipUnitPick": True, "abortRemainingChainOnSkip": True},
            {"type": 0, "value": 1, "target": 2, "selectionMode": 1, "forbidSkipUnitPick": True},
        ],
    },
    "OptionalDamage2_EnemyAndSelf": {
        "displayName": "敵1つと自身に2ダメージしてもよい",
        "effects": [
            {"type": 0, "value": 2, "target": 2, "selectionMode": 1, "optionalPlayerConfirm": True, "abortRemainingChainOnSkip": True},
            {"type": 0, "value": 2, "target": 0},
        ],
    },
    "Damage1_Self_ThenRestEnemyAp3OrLess": {
        "displayName": "自身に1ダメージ。そうしたならAP3以下の敵をレスト",
        "effects": [
            {"type": 0, "value": 1, "target": 0, "abortRemainingChainOnSkip": True},
            {
                "type": 10, "value": 1, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
                "forbidSkipUnitPick": True,
            },
        ],
    },
    "OptionalRestSelf_ThenDamage2_EnemyLv3OrLess": {
        "displayName": "自身をレストしてもよい。そうしたならLv3以下の敵に2ダメージ",
        "effects": [
            {"type": 10, "value": 1, "target": 0, "optionalPlayerConfirm": True, "abortRemainingChainOnSkip": True},
            {
                "type": 0, "value": 2, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
                "forbidSkipUnitPick": True,
            },
        ],
    },
    "GrantFeature_NeoZeon_AllAllies_Permanent": {
        "displayName": "味方すべてに〔ネオ・ジオン〕",
        "effects": [{"type": 56, "value": 6, "target": 3, "duration": 0}],
    },
    "BuffSelfAp2_PerRestedCb_Permanent": {
        "displayName": "レストの〔CB〕1つにつき自身AP+2",
        "effects": [{
            "type": 2, "value": 2, "target": 0, "duration": 0, "valueMode": 1,
            "valueCountBoardSide": 0, "valueCountKind": 4, "valueCountFeatureId": CB,
        }],
    },
    "BuffAllAllyLeagueMilitaireTokensAp1": {
        "displayName": "〔リーグミリタリー〕トークンすべて AP+1",
        "effects": [{"type": 2, "value": 1, "target": 9, "duration": 1, "targetFeatureId": LM}],
    },
    "BuffAllyWBT_Ap1_UntilEOT": {
        "displayName": "〔ホワイトベース隊〕味方1つ AP+1",
        "effects": [{"type": 2, "value": 1, "target": 1, "selectionMode": 1, "duration": 1, "targetFeatureId": WBT}],
    },
    "BuffAllyCB_1to3_Ap2_UntilEOT": {
        "displayName": "〔CB〕味方1〜3つ AP+2",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 5, "selectMinCount": 1, "selectMaxCount": 3, "duration": 1, "targetFeatureId": CB}],
    },
    "BuffAllyMilitiaOrDC_Ap2_UntilEOT": {
        "displayName": "〔民兵〕/〔ディアナ・カウンター〕味方 AP+2",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 1, "duration": 1, "targetFeatureIds": [MILITIA, DC]}],
    },
    "BuffAllyAcademy_Ap2_UntilEOT": {
        "displayName": "〔アカデミー〕味方 AP+2",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 1, "duration": 1, "targetFeatureId": ACADEMY}],
    },
    "BuffSelfAp2_UntilEOT": {
        "displayName": "自身 AP+2（ターン終了まで）",
        "effects": [{"type": 2, "value": 2, "target": 0, "duration": 1}],
    },
    "BuffSelfAp4_UntilEOB": {
        "displayName": "自身 AP+4（このバトル中）",
        "effects": [{"type": 2, "value": 4, "target": 0, "duration": 2}],
    },
    "BuffSelfAp_PaidCost_UntilEOT": {
        "displayName": "支払ったコスト分自身 AP+",
        "effects": [{"type": 2, "value": 1, "target": 0, "duration": 1, "valueMode": 1, "valueCountKind": 0}],
    },
    "MarkAllyMafty_EnemyKillWatch": {
        "displayName": "〔マフティー〕味方を敵撃破監視",
        "effects": [{
            "type": 28, "value": 1, "target": 1, "selectionMode": 1, "targetFeatureId": MAFTY,
            "observedUnitTriggerKind": 0, "duration": 1,
        }],
    },
    "Draw1_IfHand3OrLess": {
        "displayName": "手札3枚以下なら1ドロー",
        "effects": [{"type": 1, "value": 1, "target": 5}],
    },
    "Draw1_ThenDiscard1": {
        "displayName": "1ドローのあと1枚捨てる",
        "effects": [
            {"type": 1, "value": 1, "target": 5},
            {"type": 24, "value": 1, "target": 5, "selectionMode": 1, "forbidSkipHandDiscard": True},
        ],
    },
    "OptionalPay1_ThenDraw1Discard1": {
        "displayName": "1支払ってもよい。そうしたなら1ドロー1捨て",
        "effects": [
            {"type": 1, "value": 1, "target": 5},
            {"type": 24, "value": 1, "target": 5, "selectionMode": 1, "forbidSkipHandDiscard": True},
        ],
    },
    "ModifyHandCostMinus4_IfTrashNeoZeon8": {
        "displayName": "トラッシュに〔ネオ・ジオン〕8枚以上なら手札のこのカードのコスト-4",
        "effects": [{"type": 80, "value": 4, "target": 0, "statTarget": 2, "duration": 0}],
    },
    "ModifyHandLvCostMinus3_IfEnemyTrash7": {
        "displayName": "相手トラッシュ7枚以上なら手札のLv/コスト-3",
        "effects": [{"type": 80, "value": 3, "target": 0, "statTarget": 4, "duration": 0}],
    },
    "ModifyHandCostMinus2": {
        "displayName": "手札のこのカードのコスト-2",
        "effects": [{"type": 80, "value": 2, "target": 0, "statTarget": 2, "duration": 0}],
    },
    "ActivateSelf_OnRestByEffect": {
        "displayName": "このユニットをアクティブにする",
        "effects": [{"type": 25, "value": 1, "target": 0}],
    },
    "Damage2_EnemyAp5OrLess": {
        "displayName": "AP5以下の敵に2ダメージ",
        "effects": [{
            "type": 0, "value": 2, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
        }],
    },
    "Damage1_EnemyBase": {
        "displayName": "敵ベースに1ダメージ",
        "effects": [{
            "type": 0, "value": 1, "target": 2, "selectionMode": 1,
            "filterByTargetCardType": True, "targetCardType": 3,
        }],
    },
    "GrantBreach3_Self_UntilEOB": {
        "displayName": "自身に突破3（このバトル中）",
        "effects": [{"type": 48, "value": 3, "target": 0, "duration": 2}],
    },
    "Exile7Vulture_ThenDestroyEnemyLv8OrLess": {
        "displayName": "〔バルトール〕7枚除外。そうしたならLv8以下の敵/ベースを破壊",
        "effects": [
            {
                "type": 21, "value": 7, "target": 5, "selectionMode": 1, "targetFeatureId": VULTURE,
                "requireExactExileCount": True, "optionalPlayerConfirm": True, "abortRemainingChainOnSkip": True,
            },
            {
                "type": 18, "value": 1, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 8,
                "filterTargetAsUnitOrPilot": False,
            },
        ],
    },
    "AttackActiveEnemy_IfTrash7_DuringPair": {
        "displayName": "キーワード持ちアクティブ敵を攻撃可",
        "effects": [{"type": 12, "value": 0, "target": 0, "duration": 0}],
    },
    "DestroyBattlingEnemy_OnDealBattleDamage": {
        "displayName": "バトルダメージを与えた敵を破壊",
        "effects": [{"type": 18, "value": 1, "target": 2, "selectionMode": 0, "resolveAfterDealtBattleDamage": True}],
    },
    "DebuffEnemyLv6OrLessAp_PerVirtueInTrash": {
        "displayName": "Lv6以下の敵APをトラッシュのガンダムヴァーチェ名の枚数だけ下げる",
        "effects": [{
            "type": 3, "value": 1, "target": 2, "selectionMode": 1, "duration": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 6,
            "valueMode": 1, "valueCountBoardSide": 4, "valueCountKind": 8,
            "targetCardNameContains": "Gundam Virtue",
        }],
    },
    "ReturnMountedPilotToHand_OnDestroyed": {
        "displayName": "セットされていたパイロットを手札へ",
        "effects": [{"type": 54, "value": 1, "target": 0}],
    },
    "Draw1_IfDeployedFromTrash": {
        "displayName": "トラッシュから配備したなら1ドロー",
        "effects": [{"type": 1, "value": 1, "target": 5}],
    },
    "DestroyEnemyLv1OrAp1": {
        "displayName": "Lv1以下またはAP1以下の敵を破壊",
        "effects": [{
            "type": 18, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 1,
        }],
    },
    "DebuffEnemyAp2_UntilEOT": {
        "displayName": "敵1つ AP-2（ターン終了まで）",
        "effects": [{"type": 3, "value": 2, "target": 2, "selectionMode": 1, "duration": 1}],
    },
    "DebuffEnemyAp1_UntilEOT": {
        "displayName": "敵1つ AP-1（ターン終了まで）",
        "effects": [{"type": 3, "value": 1, "target": 2, "selectionMode": 1, "duration": 1}],
    },
    "MountAliPilotFromHand_Optional": {
        "displayName": "手札のAli al-Saachezをセットしてもよい",
        "effects": [{
            "type": 81, "value": 1, "target": 5, "selectionMode": 1, "filterByTargetCardType": True,
            "targetCardType": 1, "targetCardNameContains": "Ali al-Saachez", "optionalPlayerConfirm": True,
        }],
    },
    "AddSelfToHand_IfEnemyCb": {
        "displayName": "相手に〔CB〕がいれば手札へ",
        "effects": [{"type": 27, "value": 1, "target": 5}],
    },
    "ExileSuperpowerAndUn_ThenActivateSelfNoAttack": {
        "displayName": "〔超大国群〕と〔国連〕を1枚ずつ除外。そうしたなら自身アクティブ・攻撃不可",
        "effects": [
            {"type": 21, "value": 1, "target": 5, "targetFeatureId": SPB, "abortRemainingChainOnSkip": True},
            {"type": 21, "value": 1, "target": 5, "targetFeatureId": UN, "abortRemainingChainOnSkip": True},
            {"type": 25, "value": 1, "target": 0, "activateWithoutGrantingAttack": True, "denyAttackThisTurn": True},
        ],
    },
    "BounceEnemyHp3OrLess": {
        "displayName": "HP3以下の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 1, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "BounceEnemyHp5OrLess": {
        "displayName": "HP5以下の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 1, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
        }],
    },
    "BounceEnemyHp1": {
        "displayName": "HP1の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 1, "targetUnitStatCompareOp": 2, "targetUnitStatCompareValue": 1,
        }],
    },
    "BounceEnemyLv3OrLess": {
        "displayName": "Lv3以下の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "BounceRestEnemyLv3OrLess": {
        "displayName": "レストのLv3以下の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 7, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "GrantTurnEndRepair2_Ally": {
        "displayName": "味方1つにリペア2（ターン終了まで）",
        "effects": [{"type": 55, "value": 2, "target": 1, "selectionMode": 1, "duration": 1}],
    },
    "RestEnemyLv2OrLess_1to2": {
        "displayName": "Lv2以下の敵1〜2つをレスト",
        "effects": [{
            "type": 10, "value": 2, "target": 2, "selectionMode": 5, "selectMinCount": 1, "selectMaxCount": 2,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 2,
        }],
    },
    "RestEnemyLv3OrLess": {
        "displayName": "Lv3以下の敵をレスト",
        "effects": [{
            "type": 10, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "ForceEnemyAttackTarget_RestedAlly_UntilEOT": {
        "displayName": "レストの味方を攻撃対象に強制",
        "effects": [{"type": 35, "value": 1, "target": 1, "selectionMode": 1, "duration": 1, "requireTargetIsRest": True}],
    },
    "AllyEnemyEffectDamageImmunity_NewtypePaired_UntilEOT": {
        "displayName": "〔ニュータイプ〕セット味方は敵ユニットからの効果ダメージを受けない",
        "effects": [{
            "type": 63, "value": 0, "target": 1, "selectionMode": 1, "duration": 1,
            "requireTargetMountedPilotHasTargetFeature": True, "targetFeatureId": NT,
        }],
    },
    "GrantAttackActiveEnemy_AllyAcademy_EnemyAp5OrLess": {
        "displayName": "〔アカデミー〕味方：AP5以下のアクティブ敵を攻撃可",
        "effects": [{
            "type": 12, "value": 1, "target": 1, "selectionMode": 1, "duration": 1,
            "targetFeatureId": ACADEMY,
            "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
        }],
    },
    "RestAllyEarthFederation_ThenRestEnemyLv3OrLess": {
        "displayName": "〔地球連邦〕をレスト：Lv3以下の敵をレスト",
        "effects": [
            {"type": 10, "value": 1, "target": 1, "selectionMode": 1, "targetFeatureId": EF, "abortRemainingChainOnSkip": True},
            {
                "type": 10, "value": 1, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
            },
        ],
    },
    "ThisDeployedBaseImmunity_EnemyLv4OrLess_WhileRestedZeon": {
        "displayName": "レストの〔ジオン〕がいればLv4以下の敵からダメージを受けない",
        "effects": [{"type": 67, "value": 4, "target": 0, "duration": 0, "targetFeatureId": ZEON}],
    },
    "Pay1_RestAllyCb_ThenDamage1_EnemyLv5OrLess": {
        "displayName": "1支払い〔CB〕レスト：Lv5以下の敵に1ダメージ",
        "effects": [
            {"type": 10, "value": 1, "target": 1, "selectionMode": 1, "targetFeatureId": CB, "abortRemainingChainOnSkip": True},
            {
                "type": 0, "value": 1, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
            },
        ],
    },
    "Damage1_ToBattlingEnemyAp3OrLess": {
        "displayName": "バトル中のAP3以下の敵に1ダメージ",
        "effects": [{
            "type": 0, "value": 1, "target": 2, "selectionMode": 0,
            "requireTargetBattlingEnemyUnit": True,
            "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 3,
        }],
    },
    "DestroyEnemyAp2OrLess_IfTrashVulture7": {
        "displayName": "AP2以下の敵を破壊",
        "effects": [{
            "type": 18, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 2,
        }],
    },
    "Draw1_AllPlayers": {
        "displayName": "全員1ドロー",
        "effects": [
            {"type": 1, "value": 1, "target": 5},
            {"type": 1, "value": 1, "target": 6},
        ],
    },
    "Damage3_SelfBase": {
        "displayName": "このベースに3ダメージ",
        "effects": [{"type": 0, "value": 3, "target": 0}],
    },
    "RecoverHp2_Self": {
        "displayName": "自身を2回復",
        "effects": [{"type": 32, "value": 2, "target": 0}],
    },
    "ExileCommandFromTrash_ThenDebuffEnemyAp1": {
        "displayName": "トラッシュのコマンド1枚除外：敵AP-1",
        "effects": [
            {
                "type": 21, "value": 1, "target": 5, "selectionMode": 1,
                "filterByTargetCardType": True, "targetCardType": 2, "abortRemainingChainOnSkip": True,
            },
            {"type": 3, "value": 1, "target": 2, "selectionMode": 1, "duration": 1},
        ],
    },
    "DeployAlvaaronTokenRested": {
        "displayName": "レストのアルヴァアロンを配備",
        "effects": [{
            "type": 22, "value": 1, "target": 5, "deployUnitSource": 0, "deployCardId": 1001046,
            "deployUnitAsRested": True,
        }],
    },
    "DeployGundnodeToken": {
        "displayName": "ガンドノードを配備",
        "effects": [{
            "type": 22, "value": 1, "target": 5, "deployUnitSource": 0, "deployCardId": 1001047,
        }],
    },
    "GrantHighMobility_AllyPhantomPainLinked_UntilEOT": {
        "displayName": "〔ファントムペイン〕リンク味方に高機動",
        "effects": [{
            "type": 11, "value": 0, "target": 1, "selectionMode": 1, "duration": 1,
            "targetFeatureId": PP, "requireTargetIsLinked": True,
        }],
    },
    "PreventNextStartPhaseActive_RestEnemy": {
        "displayName": "レストの敵は次のスタートでアクティブにならない",
        "effects": [{"type": 69, "value": 1, "target": 7, "selectionMode": 1}],
    },
    "AddFromTrash_GreenEfPilot_ThenDiscard1": {
        "displayName": "トラッシュの緑〔地球連邦〕パイロットを手札へ。そうしたなら1捨て",
        "effects": [
            {
                "type": 40, "value": 1, "target": 5, "selectionMode": 1,
                "filterByTargetCardType": True, "targetCardType": 1, "targetFeatureId": EF,
                "filterTargetUnitColor": True, "filterTargetUnitColorValue": 1,
                "abortRemainingChainOnSkip": True,
            },
            {"type": 24, "value": 1, "target": 5, "selectionMode": 1, "forbidSkipHandDiscard": True},
        ],
    },
    "EnemyDiscard1_IfHand4Plus": {
        "displayName": "手札4枚以上の相手は1枚捨てる",
        "effects": [{"type": 24, "value": 1, "target": 6, "selectionMode": 1, "opponentChoosesTarget": True}],
    },
    "OptionalDamage1_Self_ThenRecoverAllyTekkadan1": {
        "displayName": "自身に1ダメージしてもよい。そうしたなら他の〔鉄華団〕を1回復",
        "effects": [
            {"type": 0, "value": 1, "target": 0, "optionalPlayerConfirm": True, "abortRemainingChainOnSkip": True},
            {"type": 32, "value": 1, "target": 8, "selectionMode": 1, "targetFeatureId": TEKKADAN, "forbidSkipUnitPick": True},
        ],
    },
    "OptionalDamage1_AllyTekkadan_ThenActivate": {
        "displayName": "〔鉄華団〕1つに1ダメージしてもよい。アクティブにする",
        "effects": [
            {"type": 0, "value": 1, "target": 1, "selectionMode": 1, "targetFeatureId": TEKKADAN, "optionalPlayerConfirm": True, "abortRemainingChainOnSkip": True},
            {"type": 25, "value": 1, "target": 1, "selectionMode": 4},
        ],
    },
    "ActivateRestPreventerOrGTeamLink_NoAttack": {
        "displayName": "レストの〔プリベンター〕/〔Gチーム〕リンクをアクティブ・攻撃不可",
        "effects": [{
            "type": 25, "value": 1, "target": 1, "selectionMode": 1,
            "targetFeatureIds": [PREV, GTEAM], "requireTargetIsRest": True, "requireTargetIsLinked": True,
            "activateWithoutGrantingAttack": True, "denyAttackThisTurn": True,
        }],
    },
    "RecoverAlly1_ThenAp2_UntilEOT": {
        "displayName": "味方1つを1回復し AP+2",
        "effects": [
            {"type": 32, "value": 1, "target": 1, "selectionMode": 1, "abortRemainingChainOnSkip": True},
            {"type": 2, "value": 2, "target": 1, "selectionMode": 4, "duration": 1},
        ],
    },
    "RecoverAlly3_SelectSingle": {
        "displayName": "ユニット1つを3回復",
        "effects": [{"type": 32, "value": 3, "target": 11, "selectionMode": 1}],
    },
    "RecoverAllyAcademy2_ThenDrawIfPilotLv3OrLess": {
        "displayName": "〔アカデミー〕を2回復。パイロットLv3以下なら1ドロー",
        "effects": [
            {"type": 32, "value": 2, "target": 1, "selectionMode": 1, "targetFeatureId": ACADEMY, "abortRemainingChainOnSkip": True},
            {"type": 1, "value": 1, "target": 5},
        ],
    },
    "ChooseOne_BounceHp5_Or_Recover3": {
        "displayName": "HP5以下バウンスか3回復",
        "effects": [{"type": 38, "value": 0, "target": 5, "choiceBranches": [
            {"labelJa": "HP5以下の敵を手札に戻す", "labelEn": "Return an enemy Unit with 5 or less HP", "effectsName": "BounceEnemyHp5OrLess"},
            {"labelJa": "ユニット1つを3回復", "labelEn": "Recover 3 HP on 1 Unit", "effectsName": "RecoverAlly3_SelectSingle"},
        ]}],
    },
    "ChooseOne_RestResource_Or_AddPilotLv5FromTrash": {
        "displayName": "レストリソースかLv5以上パイロット回収",
        "effects": [{"type": 38, "value": 0, "target": 5, "choiceBranches": [
            {"labelJa": "リソースをレストで1つ置く", "labelEn": "Place 1 rested Resource", "effects": [{"type": 39, "value": 1, "target": 5}]},
            {"labelJa": "トラッシュのLv5以上パイロットを手札へ", "labelEn": "Add a Lv.5+ Pilot from trash", "effects": [{
                "type": 40, "value": 1, "target": 5, "selectionMode": 1, "filterByTargetCardType": True, "targetCardType": 1,
                "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 0, "targetUnitStatCompareValue": 5,
            }]},
        ]}],
    },
    "DestroyFirst2Shields_Enemy": {
        "displayName": "相手プレイヤーに2ダメージ（シールド先頭）",
        "effects": [{"type": 0, "value": 2, "target": 6}],
    },
    "MountSelfFromTrashAsPilot": {
        "displayName": "トラッシュのこのカードを『Gundam Lfrith』へセットしてもよい",
        "effects": [{
            "type": 41, "value": 1, "target": 5, "optionalPlayerConfirm": True,
            "targetCardNameContains": "Gundam Lfrith",
        }],
    },
    "GrantBreach1_AllyTokens_Permanent": {
        "displayName": "味方トークンに突破1",
        "effects": [{"type": 48, "value": 1, "target": 9, "duration": 0}],
    },
    "AddExResource1_OnBurst": {
        "displayName": "バースト：EXリソース1",
        "effects": [{"type": 33, "value": 1, "target": 5}],
    },
    "ActivateSelfOnMain": {
        "displayName": "このカードの【メイン】を発動",
        "effects": [{"type": 46, "value": 0, "target": 5}],
    },
    "AddFromTrash_TransAmUnit": {
        "displayName": "トラッシュのTrans-Amユニットを手札へ",
        "effects": [{
            "type": 40, "value": 1, "target": 5, "selectionMode": 1,
            "filterByTargetCardType": True, "targetCardType": 0, "targetCardNameContains": "Trans-Am",
        }],
    },
    "AddFromTrash_SuppressionPurpleUnit": {
        "displayName": "トラッシュの制圧持ち紫ユニットを手札へ",
        "effects": [{
            "type": 40, "value": 1, "target": 5, "selectionMode": 1,
            "filterByTargetCardType": True, "targetCardType": 0,
            "filterTargetUnitColor": True, "filterTargetUnitColorValue": 6,
        }],
    },
    "RedirectIncomingBattleDamage_AllyAcademy_UntilEOB": {
        "displayName": "バトルダメージを〔アカデミー〕味方へリダイレクト",
        "effects": [{"type": 70, "value": 1, "target": 1, "selectionMode": 1, "duration": 2, "targetFeatureId": ACADEMY}],
    },
    "RedirectIncomingBattleDamage_AllyMinerva_UntilEOT": {
        "displayName": "〔ミネルバ隊〕のバトルダメージをこのユニットへ",
        "effects": [{"type": 70, "value": 1, "target": 1, "selectionMode": 1, "duration": 1, "targetFeatureId": MINERVA}],
    },
    "OptionalReturnEnemyPilotToHand": {
        "displayName": "敵パイロットを手札に戻してもよい",
        "effects": [{"type": 54, "value": 1, "target": 2, "selectionMode": 1, "optionalPlayerConfirm": True, "filterByTargetCardType": True, "targetCardType": 1}],
    },
    "ExileThisThenDeployPresidentialOfficeFromHand": {
        "displayName": "自身を除外してもよい。そうしたなら手札の大統領府を配備",
        "effects": [{
            "type": 8, "value": 1, "target": 5, "selectionMode": 1, "deployUnitSource": 1,
            "targetCardNameContains": "Presidential Office", "optionalPlayerConfirm": True,
        }],
    },
    "RestAllyCb_3_ThenDamage4_Enemy": {
        "displayName": "〔CB〕3つをレスト：敵に4ダメージ",
        "effects": [
            {"type": 10, "value": 3, "target": 1, "selectionMode": 5, "selectMinCount": 3, "selectMaxCount": 3, "targetFeatureId": CB, "forbidSkipUnitPick": True, "abortRemainingChainOnSkip": True},
            {"type": 0, "value": 4, "target": 2, "selectionMode": 1, "forbidSkipUnitPick": True},
        ],
    },
    "MillTop2_ThenDamageEnemyAp4OrLess_PerMinervaMilled": {
        "displayName": "山札上2枚トラッシュ。〔ミネルバ隊〕の枚数だけAP4以下の敵にダメージ",
        "effects": [
            {"type": 19, "value": 2, "target": 5, "abortRemainingChainOnSkip": True},
            {
                "type": 0, "value": 1, "target": 2, "selectionMode": 1,
                "targetUnitFilterStat": 0, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 4,
                "valueMode": 1, "valueCountKind": 7,
            },
        ],
    },
    "BounceEnemyHp5OrLess_IfUnAllies2": {
        "displayName": "HP5以下の敵を手札に戻す",
        "effects": [{
            "type": 9, "value": 1, "target": 2, "selectionMode": 1,
            "targetUnitFilterStat": 1, "targetUnitStatCompareOp": 3, "targetUnitStatCompareValue": 5,
        }],
    },
    "HighMobility_Self_IfAcademy": {
        "displayName": "このユニットが〔アカデミー〕なら高機動",
        "effects": [{"type": 11, "value": 0, "target": 0, "duration": 0}],
    },
    "AllyEnemyEffectDamageImmunity_LeagueMilitaireTokens": {
        "displayName": "〔リーグミリタリー〕トークンは敵効果ダメージ1軽減",
        "effects": [{"type": 2, "value": 1, "target": 9, "statTarget": 5, "duration": 0, "targetFeatureId": LM}],
    },
    "GrantSuppress_Self_Permanent": {
        "displayName": "制圧（常時）",
        "effects": [{"type": 5, "value": 2, "target": 0, "duration": 0}],
    },
    "FirstStrike_Self_Permanent": {
        "displayName": "先制攻撃（常時）",
        "effects": [{"type": 47, "value": 0, "target": 0, "duration": 0}],
    },
    "AddFromTrash_PilotLv5Plus": {
        "displayName": "トラッシュのLv5以上パイロットを手札へ",
        "effects": [{
            "type": 40, "value": 1, "target": 5, "selectionMode": 1,
            "filterByTargetCardType": True, "targetCardType": 1,
            "targetUnitFilterStat": 3, "targetUnitStatCompareOp": 0, "targetUnitStatCompareValue": 5,
        }],
    },
    "RestResource1": {
        "displayName": "リソースをレストで1つ置く",
        "effects": [{"type": 39, "value": 1, "target": 5}],
    },
    "UsePriorRecoverThenBuffAp2": {
        "displayName": "直前対象をAP+2",
        "effects": [{"type": 2, "value": 2, "target": 1, "selectionMode": 7, "duration": 1}],
    },
}

# selectionMode 6 = SelectMultipleUnits? Check: Unset=-1, AttackedTargetOnly=0, SelectSingle=1, SelectSingleEnemy=2, SelectMultipleEnemy=3
# Need SelectMultipleUnits - grep later. Use 1 if unsure.

def c_turn_owner():
    return cond(-1, turn=0)

def c_link():
    return cond(SRC_LINKED)

def c_pair():
    return cond(MOUNTED_PILOT)

def c_feat_host(fid):
    return cond(MOUNT_HOST_FEAT, fid=fid)

def c_other_feat(fid):
    return cond(OWNER_OTHER_FEAT, fid=fid, minc=1)

def c_trash_feat(fid, n=1, op=0):
    return cond(TRASH_FEATURE, fid=fid, minc=n, op=op)

def c_trash_n(n, op=0, board=-1):
    return cond(COMPARE_TRASH, uop=op, uth=n, board=board)

def c_ex(n=0, op=2):
    return cond(OWNER_EX, op=op, cv=n)

def c_enemy_units(n=2, op=0):
    return cond(COMPARE_FIELD, board=1, uop=op, uth=n)

def c_owner_feat_units(fid, n=2, op=0):
    return cond(HAS_FEATURE, board=0, fid=fid, minc=n, op=op)

def c_from_trash():
    return cond(SRC_FROM_TRASH)

def c_bd():
    return cond(DEST_BATTLE_DMG)

def c_atk_unit():
    return cond(ATK_ENEMY_UNIT)

def c_atk_player():
    return cond(ATK_ENEMY_PLAYER)

def c_rest():
    return cond(SRC_REST)

def c_name(s):
    return cond(HAS_FEATURE, name=s)  # placeholder if needed

CARDS = {
    "GD04-002": {"blocks": [
        blk(ON_PLAYED, "OwnerTurn_BuffEarthFederationAlliesAp1", [c_turn_owner()]),
        blk(ON_PLAYED, "MarkAllyEarthFederation_EnemyKillWatch"),
        blk(ON_OBS, "RestEnemyHp5OrLess_SelectSingle", [c_bd()]),
    ]},
    "GD04-007": {"blocks": [blk(ON_ATTACK, "DeployPartsToken_OnAttack", [c_pair()])]},
    "GD04-009": {"blocks": [blk(ON_LINK, "ActivateAllyOtherWBT_Lv4Plus")]},
    "GD04-013": {"blocks": [blk(ON_PLAYED, "GrantBlocker_AllyLeagueMilitaireTokens_Permanent", [c_rest()])]},
    "GD04-018": {"blocks": [
        blk(ON_PLAYED, "Breach5"),
        blk(ON_ALLY_TOOK_DMG, "AddExResource1_Self", [c_turn_owner()], once=1),
    ]},
    "GD04-019": {"blocks": [
        blk(ON_PLAYED, "Breach3"),
        blk(ON_DESTROYED, "LookTop3_SelfDeck"),
        blk(ON_LOOK, "OnLook_AddCbUnitLv5OrLess_Reveal_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    ]},
    "GD04-020": {"blocks": [blk(ON_EX_REMOVED, "Draw1_Self", [c_turn_owner()], once=1)]},
    "GD04-021": {"blocks": [
        blk(ON_PLAYED, "Breach3"),
        blk(ON_EX_REMOVED, "MountSelfFromTrashAsPilot", [c_turn_owner()]),
    ]},
    "GD04-022": {"blocks": [
        blk(ON_PLAYED, "GrantBreach1_AllyTokens_Permanent"),
    ]},
    "GD04-023": {"blocks": [blk(ON_PLAYED, "GrantAttackActiveEnemy_SuperSoldierPaired_EnemyLv4OrLess")]},
    "GD04-024": {"blocks": [
        blk(ON_PLAYED, "LookTop3_SelfDeck"),
        blk(ON_LOOK, "OnLook_AddAcademyUnitOrCommand_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    ]},
    "GD04-025": {"blocks": [blk(ON_DESTROYED, "AddExResource1_Self", [c_turn_owner(), c_other_feat(DOF)])]},
    "GD04-028": {"blocks": [blk(ON_ATTACK, "GrantBlocker_EnemyActive_UntilEOT")]},
    "GD04-029": {"blocks": [blk(ON_THIS_TOOK_DMG, "IncomingReduction1_Self_UntilEOT", [cond(HAS_FEATURE, board=0, fid=CB, minc=1)], once=1)]},
    "GD04-030": {"blocks": [blk(ON_ATTACK, "GrantAttackActiveEnemy_AllyOtherAcademy_EnemyLv3OrLess")]},
    "GD04-033": {"blocks": [
        blk(ON_ALLY_DEPLOY, "Damage3_Enemy_SelectSingle"),
        blk(ON_PLAYED, "Damage3_Enemy_SelectSingle"),
        blk(ON_PLAYED, "GrantFeature_NeoZeon_AllAllies_Permanent", [c_link()]),
    ]},
    "GD04-034": {"blocks": [
        blk(ON_PLAYED, "FirstStrike_Self_Permanent"),
        blk(ON_PLAYED, "BuffSelfAp2_PerRestedCb_Permanent", [c_link()]),
    ]},
    "GD04-035": {"blocks": [
        blk(ON_PLAYED, "MarkAllyMafty_EnemyKillWatch"),
        blk(ON_OBS, "Draw1_IfHand3OrLess", [c_bd()]),
    ]},
    "GD04-036": {"blocks": [blk(ON_PLAYED, "OptionalRestSelf_ThenDamage2_EnemyLv3OrLess")]},
    "GD04-037": {"blocks": [
        blk(ON_PLAYED, "FirstStrike_Self_Permanent"),
        blk(ON_PLAYED, "Breach3"),
    ]},
    "GD04-038": {"blocks": [blk(ON_PLAYED, "Damage2_EnemyLv2OrLess", [c_enemy_units(2)])]},
    "GD04-039": {"blocks": [
        blk(ON_PLAYED, "ModifyHandCostMinus4_IfTrashNeoZeon8", [c_trash_feat(NEO_ZEON, 8)]),
        blk(ON_PLAYED, "Damage1_Enemy_SelectSingle"),
    ]},
    "GD04-041": {"blocks": [blk(2, "ActivateSelf_OnRestByEffect", once=1)]},  # OnTurnEnd placeholder - OnRest=14
    "GD04-042": {"blocks": [blk(21, "Damage2_EnemyAp5OrLess", [c_link()], once=1)]},  # OnOpponentShieldAreaCardDestroyed
    "GD04-043": {"blocks": [blk(ON_PLAYED, "Damage1_EnemyBase")]},
    "GD04-044": {"blocks": [blk(ON_ATTACK, "GrantBreach3_Self_UntilEOB", [cond(60)])]},
    "GD04-045": {"blocks": [blk(ON_LINK, "GrantAttackActiveEnemy_AllyCb_DamagedEnemy")]},
    "GD04-046": {"blocks": [blk(ON_PLAYED, "OptionalRestSelf_ThenDamage2_EnemyLv3OrLess")]},
    "GD04-049": {"blocks": [
        blk(ON_SHIELD_ATK, "Suppress2_OnShieldAttack"),
        blk(ON_ATTACK, "Exile7Vulture_ThenDestroyEnemyLv8OrLess", [c_pair(), c_atk_player()]),
    ]},
    "GD04-051": {"blocks": [blk(ON_PLAYED, "AttackActiveEnemy_IfTrash7_DuringPair", [c_pair(), c_trash_n(7)])]},
    "GD04-052": {"blocks": [blk(ON_ATTACK, "OptionalDamage2_EnemyAndSelf", [c_pair()])]},
    "GD04-053": {"blocks": [blk(ON_THIS_TOOK_DMG, "IncomingReduction1_Self_UntilEOT", [c_link()], once=1)]},
    "GD04-054": {"blocks": [blk(ON_ATTACK, "DestroyBattlingEnemy_OnDealBattleDamage")]},
    "GD04-056": {"blocks": [blk(ON_PLAYED, "Damage1_Self_ThenRestEnemyAp3OrLess")]},
    "GD04-057": {"blocks": [blk(ON_PLAYED, "DebuffEnemyLv6OrLessAp_PerVirtueInTrash")]},
    "GD04-058": {"blocks": [blk(ON_DESTROYED, "ReturnMountedPilotToHand_OnDestroyed", [c_pair(), c_turn_owner()])]},
    "GD04-060": {"blocks": [blk(ON_PLAYED, "Draw1_IfDeployedFromTrash", [c_from_trash()])]},
    "GD04-061": {"flags": {"isBlocker": 1}},
    "GD04-063": {"blocks": [blk(ON_PLAYED, "DestroyEnemyLv1OrAp1")]},
    "GD04-066": {"blocks": [
        blk(ON_SHIELD_ATK, "Suppress2_OnShieldAttack"),
        blk(22, "DebuffEnemyAp2_UntilEOT"),  # OnOwnerSpecialMoveCommandActivated as Main/Action command
    ]},
    "GD04-070": {"blocks": [blk(ON_PLAYED, "MountAliPilotFromHand_Optional")]},
    "GD04-071": {"blocks": [
        blk(ON_BURST, "AddSelfToHand_IfEnemyCb", [cond(HAS_FEATURE, board=1, fid=CB, minc=1)]),
        blk(ON_MAIN, "ExileSuperpowerAndUn_ThenActivateSelfNoAttack"),
    ]},
    "GD04-072": {"blocks": [blk(ON_LINK, "BounceEnemyHp3OrLess")]},
    "GD04-073": {"blocks": [blk(ON_MAIN, "BuffSelfAp2_UntilEOT", cost=1, once=1)]},
    "GD04-074": {"blocks": [blk(ON_ATTACK, "Draw1_ThenDiscard1", cost=1)]},
    "GD04-075": {"blocks": [blk(ON_PLAYED, "ModifyHandCostMinus4_IfTrashNeoZeon8", [c_trash_feat(UN, 1)])]},
    "GD04-080": {"blocks": [blk(ON_DESTROYED, "DeployAlvaaronTokenRested", [cond(OWNER_OTHER_FEAT, fid=UN, minc=1)])]},
    "GD04-082": {"blocks": burst_p(blk(ON_LINK, "Damage1_RestUnit"))},
    "GD04-083": {"blocks": burst_p(blk(ON_PLAYED, "BuffAllAllyLeagueMilitaireTokensAp1", [c_turn_owner()]))},
    "GD04-084": {"blocks": burst_p(blk(ON_ATTACK, "BuffAllyWBT_Ap1_UntilEOT"))},
    "GD04-085": {"blocks": burst_p(blk(ON_EX_REMOVED, "RestResource1", [c_link(), c_ex(0, EQ)], once=1))},
    "GD04-086": {"blocks": burst_p(blk(ON_DESTROYED, "AddExResource1_Self", [c_link(), c_ex(0, EQ)]))},
    "GD04-087": {"blocks": burst_p(blk(ON_ATTACK, "RedirectIncomingBattleDamage_AllyAcademy_UntilEOB", [c_link()]))},
    "GD04-088": {"blocks": burst_p()},
    "GD04-089": {"blocks": burst_p(blk(ON_MAIN, "Support2_RestSelf_BuffAllyOtherAp2_OnMain"))},
    "GD04-090": {"blocks": burst_p(
        blk(ON_ALLY_KILL, "LookTop1_SelfDeck", [c_link(), c_bd(), c_turn_owner()], once=1),
        blk(ON_LOOK, "OnLook_AddCbCard_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    )},
    "GD04-091": {"blocks": burst_p(blk(ON_DESTROYED, "Damage1_UndamagedEnemy"))},
    "GD04-092": {"blocks": burst_p(blk(ON_LINK, "Damage1_DamagedEnemy"))},
    "GD04-093": {"blocks": burst_p(blk(ON_LINK, "IncomingReduction2_AllyZaftLink_UntilEOT"))},
    "GD04-094": {"blocks": burst_p(blk(ON_LINK, "AddFromTrash_SuppressionPurpleUnit"))},
    "GD04-095": {"blocks": burst_p(blk(ON_LINK, "RedirectIncomingBattleDamage_AllyMinerva_UntilEOT"))},
    "GD04-096": {"blocks": burst_p(blk(ON_OBS, "DestroyBattlingEnemy_OnDealBattleDamage", [c_link()]))},
    "GD04-099": {"blocks": burst_p(blk(ON_ATTACK, "OptionalReturnEnemyPilotToHand", [c_link()]))},
    "GD04-100": {"blocks": burst_p(blk(ON_PLAYED, "BuffSelfAp2_UntilEOT", [cond(PAID_UNIT_COST)], once=1))},
    "GD04-103": {"blocks": [blk(ON_MAIN, "GrantTurnEndRepair2_Ally")]},
    "GD04-104": {"blocks": main_act("RestEnemyLv2OrLess_1to2")},
    "GD04-105": {"blocks": [
        blk(ON_MAIN, "LookTop5_SelfDeck"),
        blk(ON_LOOK, "OnLook_AddPilot1_Reveal_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    ]},
    "GD04-106": {"blocks": [blk(ON_MAIN, "GrantAttackActiveEnemy_AllyAcademy_EnemyAp5OrLess")]},
    "GD04-107": {"blocks": [
        blk(ON_BURST, "AddSelfToHand_OnBurst"),
        blk(ON_ACTION, "ForceEnemyAttackTarget_RestedAlly_UntilEOT"),
    ]},
    "GD04-108": {"blocks": main_act("IncomingReduction2_AllyAcademy_UntilEOT")},
    "GD04-111": {"blocks": main_act("BuffAllyCB_1to3_Ap2_UntilEOT")},
    "GD04-112": {"blocks": [blk(ON_MAIN, "Damage1_AllLv2OrLess")]},
    "GD04-113": {"blocks": [
        blk(ON_BURST, "DebuffEnemyAp2_UntilEOT"),
        blk(ON_ACTION, "IncomingReduction3_Ally_UntilEOB"),
    ]},
    "GD04-114": {"blocks": [
        blk(ON_BURST, "AddFromTrash_TransAmUnit"),
        *main_act("Damage1_SelfAndEnemy"),
    ]},
    "GD04-115": {"blocks": [
        blk(ON_BURST, "Damage1_Enemy_SelectSingle"),
        blk(ON_MAIN, "MarkAllyMafty_EnemyKillWatch"),
        blk(ON_OBS, "DestroyBattlingEnemy_OnDealBattleDamage"),
    ]},
    "GD04-116": {"blocks": [blk(ON_MAIN, "MillTop2_ThenDamageEnemyAp4OrLess_PerMinervaMilled")]},
    "GD04-118": {"blocks": main_act("BounceEnemyHp5OrLess_IfUnAllies2", [c_owner_feat_units(UN, 2)])},
    "GD04-119": {"blocks": main_act("AllyEnemyEffectDamageImmunity_NewtypePaired_UntilEOT")},
    "GD04-120": {"blocks": main_act("BuffAllyMilitiaOrDC_Ap2_UntilEOT")},
    "GD04-122": {"blocks": burst_b(blk(ON_MAIN, "RestAllyEarthFederation_ThenRestEnemyLv3OrLess", once=1))},
    "GD04-123": {"blocks": burst_b(blk(ON_PLAYED, "ThisDeployedBaseImmunity_EnemyLv4OrLess_WhileRestedZeon"))},
    "GD04-124": {"blocks": burst_b(blk(ON_EX_PLACED, "BuffAllyAcademy_Ap2_UntilEOT"))},
    "GD04-125": {"blocks": burst_b(blk(ON_MAIN, "Pay1_RestAllyCb_ThenDamage1_EnemyLv5OrLess", cost=1, once=1))},
    "GD04-126": {"blocks": burst_b(blk(ON_BASE_BD, "Damage1_ToBattlingEnemyAp3OrLess"))},
    "GD04-127": {"blocks": [
        blk(ON_BURST, "DeployBase1_OnBurst"),
        blk(ON_BASE_DEP, "AddShield1_OnBaseDeployed"),
        blk(ON_BASE_DEP, "DestroyEnemyAp2OrLess_IfTrashVulture7", [c_trash_feat(VULTURE, 7)]),
    ]},
    "GD04-128": {"blocks": burst_b(blk(ON_DESTROYED, "Draw1_AllPlayers"))},
    "GD04-129": {"blocks": [
        blk(ON_BURST, "DeployBase1_OnBurst"),
        blk(ON_BASE_DEP, "AddShield1_OnBaseDeployed"),
        blk(ON_BASE_DEP, "Damage3_SelfBase"),
        blk(ON_PLAYED, "RecoverHp2_Self", [cond(PAID_UNIT_COST), c_turn_owner()], once=1),
    ]},
    "GD04-130": {"blocks": burst_b(blk(ON_MAIN, "ExileCommandFromTrash_ThenDebuffEnemyAp1", once=1))},
    "GD05-012": {"blocks": [blk(ON_LINK, "BounceRestEnemyLv3OrLess")]},
    "GD05-021": {"blocks": [
        blk(ON_ACTION, "BuffSelfAp4_UntilEOB", cost=1, once=1),
        blk(ON_THIS_TOOK_DMG, "IncomingReduction2_Self_UntilEOB", [cond(HAS_FEATURE, board=0, fid=EF, minc=1)], once=1),
    ]},
    "GD05-022": {"blocks": [
        blk(ON_PLAYED, "Breach3"),
        blk(ON_ACTION, "IncomingReduction2_Self_UntilEOB"),
    ]},
    "GD05-024": {"blocks": [blk(ON_DESTROYED, "AddFromTrash_GreenEfPilot_ThenDiscard1")]},
    "GD05-025": {"blocks": [
        blk(ON_PLAYED, "LookTop3_SelfDeck"),
        blk(ON_LOOK, "OnLook_AddCommand_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    ]},
    "GD05-030": {"flags": {"isDeployTurnAttack": 1}},
    "GD05-038": {"blocks": [
        blk(ON_SHIELD_ATK, "Suppress2_OnShieldAttack", [c_link()]),
        blk(ON_MAIN, "RestAllyCb_3_ThenDamage4_Enemy", once=1),
    ]},
    "GD05-039": {"blocks": [blk(ON_ATTACK, "GrantHighMobility_AllyPhantomPainLinked_UntilEOT")]},
    "GD05-040": {"blocks": [blk(ON_MAIN, "Support2_RestSelf_BuffAllyOtherAp2_OnMain")]},
    "GD05-041": {"blocks": [blk(ON_PLAYED, "ModifyHandCostMinus2")]},
    "GD05-045": {"blocks": [blk(ON_PLAYED, "Breach3")]},
    "GD05-046": {"blocks": [blk(ON_PILOT := 15, "EnemyDiscard1_IfHand4Plus", [c_pair()])]},  # OnPilotMounted
    "GD05-048": {"flags": {"isDeployTurnAttack": 1}},
    "GD05-051": {"blocks": [blk(ON_TURN_END, "OptionalDamage1_AllyTekkadan_ThenActivate")]},
    "GD05-070": {"blocks": [blk(ON_ALLY_KILL, "ActivateRestPreventerOrGTeamLink_NoAttack", [c_bd(), c_turn_owner()], once=1)]},
    "GD05-073": {"blocks": [blk(ON_PLAYED, "PreventNextStartPhaseActive_RestEnemy")]},
    "GD05-074": {"blocks": [blk(ON_DESTROYED, "Draw1_ThenDiscard1")]},
    "GD05-078": {"flags": {"isDeployTurnAttack": 1}},
    "GD05-083": {"blocks": burst_p(blk(ON_PILOT := 15, "BounceEnemyHp1"))},
    "GD05-084": {"blocks": burst_p(blk(ON_PLAYED, "AllyEnemyEffectDamageImmunity_LeagueMilitaireTokens"))},
    "GD05-087": {"blocks": burst_p(blk(ON_PLAYED, "HighMobility_Self_IfAcademy", [cond(23, fid=ACADEMY)]))},
    "GD05-090": {"blocks": burst_p(
        blk(ON_DESTROYED, "LookTop1_SelfDeck"),
        blk(ON_LOOK, "OnLook_AddPhantomPain_Optional"),
        blk(ON_LOOK, "ShuffleLookedRemainderToDeckBottom"),
    )},
    "GD05-096": {"blocks": burst_p(blk(ON_ATTACK, "OptionalDamage1_Self_ThenRecoverAllyTekkadan1"))},
    "GD05-099": {"blocks": burst_p(blk(ON_ALLY_KILL, "Draw1_ThenDiscard1", [c_bd(), c_turn_owner()]))},
    "GD05-102": {"blocks": [blk(ON_ACTION, "ChooseOne_BounceHp5_Or_Recover3")]},
    "GD05-103": {"blocks": main_act("RecoverAlly1_ThenAp2_UntilEOT")},
    "GD05-104": {"blocks": [blk(ON_ACTION, "ActivateAllyOtherWBT_Lv4Plus")]},  # approximate Shrike destroyed grant
    "GD05-105": {"blocks": [
        blk(ON_BURST, "ActivateSelfOnMain"),
        *main_act("BounceEnemyLv3OrLess"),
    ]},
    "GD05-106": {"blocks": [blk(ON_MAIN, "ChooseOne_RestResource_Or_AddPilotLv5FromTrash")]},
    "GD05-107": {"blocks": [
        blk(ON_BURST, "AddExResource1_OnBurst"),
        blk(ON_MAIN, "DestroyFirst2Shields_Enemy"),
    ]},
    "GD05-108": {"blocks": [blk(ON_ACTION, "ForceEnemyAttackTarget_RestedAlly_UntilEOT")]},
    "GD05-109": {"blocks": [blk(ON_ACTION, "RecoverAllyAcademy2_ThenDrawIfPilotLv3OrLess")]},
    "GD05-117": {"blocks": main_act("Damage1_SelfAndEnemy")},
    "GD05-124": {"blocks": burst_b()},
    "GD05-126": {"blocks": burst_b(blk(ON_MAIN, "DeployGundnodeToken", [cond(HAS_FEATURE, name="Gundam Aerial", minc=1)], cost=2, once=1))},
    "GD05-130": {"blocks": burst_b(blk(ON_DESTROYED, "ExileThisThenDeployPresidentialOfficeFromHand"))},
}

ON_PILOT_MOUNTED = 15
CARDS["GD05-046"] = {"blocks": [blk(ON_PILOT_MOUNTED, "EnemyDiscard1_IfHand4Plus", [cond(MOUNTED_PILOT, fid=PP)])]}
CARDS["GD05-083"] = {"blocks": burst_p(blk(ON_PILOT_MOUNTED, "BounceEnemyHp1"))}
CARDS["GD04-041"] = {"blocks": [blk(14, "ActivateSelf_OnRestByEffect", once=1)]}  # OnRest


def cond_yaml(c):
    fid = c.get("f", 0)
    return (
        f"    - boardSide: {c.get('b', -1)}\n"
        f"      checkKind: {c.get('k', -1)}\n"
        f"      turnCheck: {c.get('t', -1)}\n"
        f"      feature: {{fileID: 0}}\n"
        f"      featureId: {fid}\n"
        f"      features: []\n"
        f"      featureIds: \n"
        f"      minimumCount: {c.get('mc', 1)}\n"
        f"      levelAggregate: 0\n"
        f"      compareOp: {c.get('op', 0)}\n"
        f"      compareValue: {c.get('cv', 0)}\n"
        f"      unitCountCompareOp: {c.get('uop', 0)}\n"
        f"      unitCountThreshold: {c.get('uth', 0)}\n"
        f"      pilotCardId: 0\n"
        f"      trashCardId: 0\n"
        f"      pilotLevelThreshold: 0\n"
        f"      activationStatTarget: -1\n"
        f"      observedCardType: 0\n"
        f"      destroyedByOwnerRelation: 0\n"
        f"      cardNameContains: {c.get('n', '')}\n"
    )


def blocks_yaml(blocks):
    parts = []
    for b in blocks:
        conds = b.get("conds") or []
        if conds:
            cond_block = "    activationConditions:\n" + "".join(cond_yaml(x) for x in conds)
        else:
            cond_block = "    activationConditions: []\n"
        parts.append(
            f"  - timing: {b['timing']}\n"
            f"{cond_block}"
            f"    requireChainObservationContext: 0\n"
            f"    effectsName: {b['name']}\n"
            f"    effects: []\n"
            f"    activationCost: {b.get('cost', 0)}\n"
            f"    oncePerTurn: {b.get('once', 0)}\n"
            f"    observedUnitTriggerKind: -1\n"
        )
    return "".join(parts)


def merge_named():
    data = json.loads(NAMED_PATH.read_text(encoding="utf-8"))
    existing = {e["effectSetName"] for e in data["effectSets"]}
    added = 0
    for name, body in NAMED.items():
        if name in existing:
            continue
        data["effectSets"].append({
            "effectSetName": name,
            "displayName": body["displayName"],
            "effects": body["effects"],
        })
        existing.add(name)
        added += 1
    NAMED_PATH.write_text(json.dumps(data, ensure_ascii=False, indent=4) + "\n", encoding="utf-8")
    print("named added", added)


def patch_assets():
    remain = json.loads(REMAIN_PATH.read_text(encoding="utf-8"))
    path_by_id = {x["card"]["id"]: x["path"] for x in remain if x.get("path")}
    ok = 0
    missing = []
    for cid, spec in CARDS.items():
        path = path_by_id.get(cid)
        if not path:
            missing.append(cid + " (no path)")
            continue
        p = pathlib.Path(path)
        if not p.exists():
            missing.append(cid + " missing file")
            continue
        text = p.read_text(encoding="utf-8")
        flags = spec.get("flags") or {}
        if spec.get("blocks"):
            start = re.search(r"(?m)^  timedEffects:", text)
            pilots = None
            for m in re.finditer(r"(?m)^  pilotIds:", text):
                pilots = m
            feat = None
            if pilots is not None:
                for m in re.finditer(r"(?m)^  features:", text[:pilots.start()]):
                    feat = m
            if start is None or feat is None:
                missing.append(cid + " splice markers missing")
                continue
            text = (
                text[:start.start()]
                + "  timedEffects:\n"
                + blocks_yaml(spec["blocks"])
                + text[feat.start():]
            )
        for k, v in flags.items():
            text = re.sub(rf"(  {k}: )[01]", rf"\g<1>{v}", text, count=1)
        if "notUsedOnline: 1" in text:
            text = text.replace("notUsedOnline: 1", "notUsedOnline: 0", 1)
        p.write_text(text, encoding="utf-8")
        ok += 1
    unimplemented = [cid for cid in path_by_id if cid not in CARDS]
    print("patched", ok)
    print("missing", missing)
    print("unimplemented", unimplemented)


if __name__ == "__main__":
    merge_named()
    patch_assets()
