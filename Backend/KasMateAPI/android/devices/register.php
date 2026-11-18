<?php
require_once __DIR__ . '/../../config/database.php';
require_once __DIR__ . '/../../helpers/response.php';
require_once __DIR__ . '/../../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to register this device for notifications.');
}

$input = readJsonInput();
$installationId = trim((string) ($input['installationId'] ?? ''));
if ($installationId === '' || strlen($installationId) > 512) {
    sendResponse(400, null, 'A valid installationId is required.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'INSERT INTO student_push_tokens (student_id, token_hash, installation_id, session_expires_at)
         VALUES (?, ?, ?, ?)
         ON DUPLICATE KEY UPDATE student_id = VALUES(student_id),
                                 installation_id = VALUES(installation_id),
                                 session_expires_at = VALUES(session_expires_at),
                                 updated_at = CURRENT_TIMESTAMP'
    );
    $statement->execute([
        (int) $student['id'],
        hash('sha256', $installationId),
        $installationId,
        $student['session_expires_at'],
    ]);

    sendResponse(200, ['registered' => true]);
} catch (Throwable $exception) {
    error_log('KasMate Android device registration failed: ' . $exception->getMessage());
    sendResponse(503, null, 'This device could not be registered for notifications.');
}
