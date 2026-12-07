package com.gcgonline.agesignals;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.util.Log;

import com.google.android.play.agesignals.AgeSignalsAccessRequest;
import com.google.android.play.agesignals.AgeSignalsManager;
import com.google.android.play.agesignals.AgeSignalsManagerFactory;
import com.google.android.play.agesignals.AgeSignalsRequest;
import com.google.android.play.agesignals.ApplicableAgeFeaturesRequest;
import com.google.android.play.agesignals.model.AgeSignalsStatus;
import com.google.android.play.agesignals.model.ApplicableAgeFeature;

import java.lang.reflect.Method;
import java.util.Date;
import java.util.Set;

/**
 * Unity から Play Age Signals API を呼ぶ橋渡し。
 * 起動時に年齢シグナルをリクエストし、結果を UnitySendMessage で返す。
 */
public final class PlayAgeSignalsBridge {
    private static final String TAG = "PlayAgeSignals";
    private static final String UNITY_METHOD = "OnAgeSignalsNativeResult";

    private PlayAgeSignalsBridge() {
    }

    public static void requestAgeSignals(final Activity activity, final String gameObjectName) {
        if (activity == null || gameObjectName == null || gameObjectName.length() == 0) {
            Log.w(TAG, "requestAgeSignals skipped: missing activity or gameObject");
            return;
        }

        try {
            final AgeSignalsManager manager = AgeSignalsManagerFactory.create(activity.getApplicationContext());
            manager.getApplicableAgeFeatures(ApplicableAgeFeaturesRequest.builder().build())
                    .addOnSuccessListener(featuresResult -> {
                        boolean mandatory = false;
                        try {
                            Set<Integer> features = featuresResult.features();
                            mandatory = features != null
                                    && features.contains(ApplicableAgeFeature.MANDATORY_SHARING);
                        } catch (Exception e) {
                            Log.w(TAG, "features() parse failed", e);
                        }

                        requestAccess(activity, manager, gameObjectName, mandatory);
                    })
                    .addOnFailureListener(e -> {
                        Log.w(TAG, "getApplicableAgeFeatures failed", e);
                        requestAccess(activity, manager, gameObjectName, false);
                    });
        } catch (Exception e) {
            Log.e(TAG, "AgeSignalsManager init failed", e);
            send(gameObjectName, buildPayload("ERROR", false, null, null, null, null, null, e.getMessage()));
        }
    }

    public static void openPlayStore(final Activity activity) {
        if (activity == null) {
            return;
        }

        String pkg = activity.getPackageName();
        try {
            Intent market = new Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=" + pkg));
            market.setPackage("com.android.vending");
            market.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            activity.startActivity(market);
        } catch (Exception e) {
            try {
                Intent web = new Intent(
                        Intent.ACTION_VIEW,
                        Uri.parse("https://play.google.com/store/apps/details?id=" + pkg));
                web.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                activity.startActivity(web);
            } catch (Exception webError) {
                Log.e(TAG, "openPlayStore failed", webError);
            }
        }
    }

    private static void requestAccess(
            final Activity activity,
            final AgeSignalsManager manager,
            final String gameObjectName,
            final boolean mandatorySharing) {
        AgeSignalsAccessRequest accessRequest = AgeSignalsAccessRequest.builder()
                .setActivity(activity)
                .build();

        manager.requestAgeSignalsAccess(accessRequest)
                .addOnSuccessListener(accessResult -> {
                    Integer status = accessResult.ageSignalsStatus();
                    String statusName = statusName(status);
                    if (status != null && status == AgeSignalsStatus.SHARED) {
                        checkSignals(manager, gameObjectName, mandatorySharing, statusName);
                    } else {
                        send(gameObjectName, buildPayload(
                                statusName,
                                mandatorySharing,
                                null,
                                null,
                                null,
                                null,
                                null,
                                null));
                    }
                })
                .addOnFailureListener(e -> {
                    Log.w(TAG, "requestAgeSignalsAccess failed", e);
                    send(gameObjectName, buildPayload(
                            "ERROR",
                            mandatorySharing,
                            null,
                            null,
                            null,
                            null,
                            null,
                            e.getMessage()));
                });
    }

    private static void checkSignals(
            AgeSignalsManager manager,
            String gameObjectName,
            boolean mandatorySharing,
            String statusName) {
        manager.checkAgeSignals(AgeSignalsRequest.builder().build())
                .addOnSuccessListener(result -> {
                    Integer lower = result.ageLower();
                    Integer upper = result.ageUpper();
                    Integer source = result.ageRangeSource();
                    String installId = result.installId();
                    Date changeDate = result.significantChangeApprovalDate();
                    send(gameObjectName, buildPayload(
                            statusName,
                            mandatorySharing,
                            lower,
                            upper,
                            source,
                            installId,
                            changeDate,
                            null));
                })
                .addOnFailureListener(e -> {
                    Log.w(TAG, "checkAgeSignals failed", e);
                    send(gameObjectName, buildPayload(
                            "ERROR",
                            mandatorySharing,
                            null,
                            null,
                            null,
                            null,
                            null,
                            e.getMessage()));
                });
    }

    private static String statusName(Integer status) {
        if (status == null) {
            return "UNKNOWN";
        }

        if (status == AgeSignalsStatus.SHARED) {
            return "SHARED";
        }

        if (status == AgeSignalsStatus.NOT_SHARED) {
            return "NOT_SHARED";
        }

        if (status == AgeSignalsStatus.VERIFICATION_REQUIRED) {
            return "VERIFICATION_REQUIRED";
        }

        return "UNKNOWN_" + status;
    }

    private static String buildPayload(
            String status,
            boolean mandatorySharing,
            Integer ageLower,
            Integer ageUpper,
            Integer ageRangeSource,
            String installId,
            Date significantChangeDate,
            String error) {
        StringBuilder sb = new StringBuilder();
        append(sb, "status", status);
        append(sb, "mandatory", mandatorySharing ? "1" : "0");
        append(sb, "ageLower", ageLower == null ? "" : String.valueOf(ageLower));
        append(sb, "ageUpper", ageUpper == null ? "" : String.valueOf(ageUpper));
        append(sb, "ageRangeSource", ageRangeSource == null ? "" : String.valueOf(ageRangeSource));
        append(sb, "installId", installId == null ? "" : installId);
        append(sb, "changeDate", significantChangeDate == null ? "" : String.valueOf(significantChangeDate.getTime()));
        append(sb, "error", error == null ? "" : error.replace('|', '/').replace(';', ','));
        return sb.toString();
    }

    private static void append(StringBuilder sb, String key, String value) {
        if (sb.length() > 0) {
            sb.append(';');
        }

        sb.append(key).append('=').append(value == null ? "" : value);
    }

    private static void send(String gameObjectName, String payload) {
        try {
            Class<?> unityPlayer = Class.forName("com.unity3d.player.UnityPlayer");
            Method method = unityPlayer.getMethod(
                    "UnitySendMessage",
                    String.class,
                    String.class,
                    String.class);
            method.invoke(null, gameObjectName, UNITY_METHOD, payload);
        } catch (Exception e) {
            Log.e(TAG, "UnitySendMessage failed: " + payload, e);
        }
    }
}
