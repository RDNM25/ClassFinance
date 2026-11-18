<?php
function sendStudentPushNotifications(PDO $pdo, array $notifications): void
{
    if (!$notifications) {
        return;
    }

    $serviceAccountPath = trim((string) (getenv('KASMATE_FIREBASE_SERVICE_ACCOUNT') ?: ''));
    if ($serviceAccountPath === '' || !is_file($serviceAccountPath)) {
        return;
    }
    if (!extension_loaded('curl') || !extension_loaded('openssl')) {
        error_log('KasMate FCM is not configured: PHP cURL and OpenSSL extensions are required.');
        return;
    }

    try {
        $account = json_decode((string) file_get_contents($serviceAccountPath), true, 512, JSON_THROW_ON_ERROR);
        $projectId = trim((string) (getenv('KASMATE_FIREBASE_PROJECT_ID') ?: ($account['project_id'] ?? '')));
        if ($projectId === '' || empty($account['client_email']) || empty($account['private_key'])) {
            throw new RuntimeException('The Firebase project ID or service account key is missing.');
        }
        $accessToken = kasmateFirebaseAccessToken($account);
        $deviceQuery = $pdo->prepare(
            'SELECT token_hash, installation_id FROM student_push_tokens
             WHERE student_id = ? AND session_expires_at > NOW()'
        );
        $deleteDevice = $pdo->prepare(
            'DELETE FROM student_push_tokens WHERE token_hash = ?'
        );

        foreach ($notifications as $notification) {
            $studentId = (int) ($notification['studentId'] ?? 0);
            if ($studentId < 1) {
                continue;
            }
            $deviceQuery->execute([$studentId]);
            foreach ($deviceQuery->fetchAll() as $device) {
                $payload = [
                    'message' => [
                        'fid' => $device['installation_id'],
                        'data' => [
                            'notificationId' => (string) ($notification['id'] ?? ''),
                            'studentId' => (string) $studentId,
                            'title' => (string) ($notification['title'] ?? 'KasMate'),
                            'body' => (string) ($notification['message'] ?? ''),
                        ],
                        'android' => [
                            'priority' => 'HIGH',
                            'ttl' => '86400s',
                        ],
                    ],
                ];

                try {
                    [$status, $response] = kasmateFirebasePost(
                        'https://fcm.googleapis.com/v1/projects/' . rawurlencode($projectId) . '/messages:send',
                        json_encode($payload, JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR),
                        $accessToken
                    );
                    $fcmErrorCode = '';
                    foreach (($response['error']['details'] ?? []) as $detail) {
                        if (($detail['@type'] ?? '') === 'type.googleapis.com/google.firebase.fcm.v1.FcmError') {
                            $fcmErrorCode = (string) ($detail['errorCode'] ?? '');
                            break;
                        }
                    }
                    if ($fcmErrorCode === 'UNREGISTERED') {
                        $deleteDevice->execute([$device['token_hash']]);
                    } elseif ($status < 200 || $status >= 300) {
                        error_log('KasMate FCM send failed (HTTP ' . $status . ', code ' . $fcmErrorCode . ').');
                    }
                } catch (Throwable $exception) {
                    error_log('KasMate FCM send failed: ' . $exception->getMessage());
                }
            }
        }
    } catch (Throwable $exception) {
        error_log('KasMate FCM dispatch failed: ' . $exception->getMessage());
    }
}

function kasmateFirebaseAccessToken(array $account): string
{
    $now = time();
    $header = kasmateBase64Url(json_encode(['alg' => 'RS256', 'typ' => 'JWT'], JSON_THROW_ON_ERROR));
    $claims = kasmateBase64Url(json_encode([
        'iss' => $account['client_email'],
        'scope' => 'https://www.googleapis.com/auth/firebase.messaging',
        'aud' => 'https://oauth2.googleapis.com/token',
        'iat' => $now,
        'exp' => $now + 3600,
    ], JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR));
    $unsignedJwt = $header . '.' . $claims;
    if (!openssl_sign($unsignedJwt, $signature, $account['private_key'], OPENSSL_ALGO_SHA256)) {
        throw new RuntimeException('The Firebase service account key could not sign a request.');
    }
    $assertion = $unsignedJwt . '.' . kasmateBase64Url($signature);
    $curl = curl_init('https://oauth2.googleapis.com/token');
    curl_setopt_array($curl, [
        CURLOPT_POST => true,
        CURLOPT_POSTFIELDS => http_build_query([
            'grant_type' => 'urn:ietf:params:oauth:grant-type:jwt-bearer',
            'assertion' => $assertion,
        ]),
        CURLOPT_HTTPHEADER => ['Content-Type: application/x-www-form-urlencoded'],
        CURLOPT_RETURNTRANSFER => true,
        CURLOPT_CONNECTTIMEOUT => 5,
        CURLOPT_TIMEOUT => 15,
    ]);
    $body = curl_exec($curl);
    $status = (int) curl_getinfo($curl, CURLINFO_RESPONSE_CODE);
    $error = curl_error($curl);
    curl_close($curl);
    if ($body === false || $status < 200 || $status >= 300) {
        throw new RuntimeException('Firebase OAuth token request failed (HTTP ' . $status . '): ' . $error);
    }

    $response = json_decode((string) $body, true, 512, JSON_THROW_ON_ERROR);
    $token = (string) ($response['access_token'] ?? '');
    if ($token === '') {
        throw new RuntimeException('Firebase OAuth returned no access token.');
    }
    return $token;
}

function kasmateFirebasePost(string $url, string $payload, string $accessToken): array
{
    $curl = curl_init($url);
    curl_setopt_array($curl, [
        CURLOPT_POST => true,
        CURLOPT_POSTFIELDS => $payload,
        CURLOPT_HTTPHEADER => [
            'Authorization: Bearer ' . $accessToken,
            'Content-Type: application/json; charset=utf-8',
        ],
        CURLOPT_RETURNTRANSFER => true,
        CURLOPT_CONNECTTIMEOUT => 5,
        CURLOPT_TIMEOUT => 10,
    ]);
    $body = curl_exec($curl);
    $status = (int) curl_getinfo($curl, CURLINFO_RESPONSE_CODE);
    $error = curl_error($curl);
    curl_close($curl);
    if ($body === false) {
        throw new RuntimeException('Firebase send request failed: ' . $error);
    }

    $response = json_decode((string) $body, true);
    return [$status, is_array($response) ? $response : []];
}

function kasmateBase64Url(string $value): string
{
    return rtrim(strtr(base64_encode($value), '+/', '-_'), '=');
}
