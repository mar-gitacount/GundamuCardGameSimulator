using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD07-020：セット中のパイロットを、パイロットがいない〔AGEシステム〕ユニットへ付け替える。
/// </summary>
public partial class BattleGameMain
{
    private void BeginMovePairedPilotOnMain(
        CardController source,
        PlayerType side,
        EffectData effect,
        List<CardController> candidates,
        Action onMoved,
        Action onCancelled)
    {
        if (source == null || effect == null || candidates == null || candidates.Count == 0)
        {
            onCancelled?.Invoke();
            return;
        }

        if (side == PlayerType.Enemy && !RequiresInteractiveManualUnitSelectionUi(side))
        {
            EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(side, source, null, null);
            CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
            if (picked == null)
            {
                onCancelled?.Invoke();
                return;
            }

            StartCoroutine(CoMovePairedPilot(source, picked, side, onMoved));
            return;
        }

        OpenManualUnitTargetSelectionUI(
            source,
            side,
            effect,
            candidates,
            null,
            picked =>
            {
                if (picked == null)
                {
                    onCancelled?.Invoke();
                    return;
                }

                StartCoroutine(CoMovePairedPilot(source, picked, side, onMoved));
            });
    }

    private IEnumerator CoMovePairedPilot(
        CardController sourceUnit,
        CardController destination,
        PlayerType ownerType,
        Action onComplete)
    {
        CardController pilot = sourceUnit != null ? sourceUnit.MountedPilot : null;
        if (pilot == null
            || pilot.Data == null
            || destination == null
            || !destination.CanMountPilot())
        {
            Debug.Log("[MovePilot] 付け替えできません。");
            onComplete?.Invoke();
            yield break;
        }

        CardController detached = sourceUnit.DetachMountedPilotWithoutDestroy();
        if (detached == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        RefreshAllFieldOwnerTurnPassives();
        if (!destination.TryAttachPilot(detached))
        {
            sourceUnit.TryAttachPilot(detached);
            RefreshAllFieldOwnerTurnPassives();
            Debug.LogWarning(
                $"[MovePilot] 失敗 {detached.Data.cardName} → {destination.Data?.cardName}");
            onComplete?.Invoke();
            yield break;
        }

        ApplyOnPilotMountedAllyBuffsDirect(destination, detached, ownerType);
        if (ownerType == PlayerType.Player)
        {
            AssignBattleInstanceIdIfNeeded(sourceUnit);
            AssignBattleInstanceIdIfNeeded(destination);
            NotifyLocalPilotMounted(destination, detached, sourceUnit);
        }

        ApplyUnitAttackFlgFromLink(destination, ownerType);
        TryGrantOperationMeteorFirstStrikeOnPilotMount(destination, detached, ownerType);
        Debug.Log(
            $"[MovePilot] {detached.Data.cardName} を {sourceUnit.Data.cardName} から "
            + $"{destination.Data.cardName} へ付け替え");

        bool mountChainDone = false;
        TriggerOnPilotMountedEffects(destination, detached, ownerType, () =>
        {
            TriggerOnLinkEffects(destination, detached, ownerType, () =>
            {
                RefreshAllFieldOwnerTurnPassives();
                mountChainDone = true;
            });
        });
        yield return new WaitUntil(() => mountChainDone);
        onComplete?.Invoke();
    }
}
