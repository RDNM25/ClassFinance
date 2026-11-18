<?php
require_once __DIR__ . '/../../config/database.php';
require_once __DIR__ . '/../../helpers/response.php';
require_once __DIR__ . '/../../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to mark a notification as read.');
}

$input = readJsonInput();
$notificationId = filter_var($input['notificationId'] ?? null, FILTER_VALIDATE_INT);
if ($notificationId === false || $notificationId === null || $notificationId < 1) {
    sendResponse(400, null, 'A positive notificationId is required.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'UPDATE notifications SET is_read = 1 WHERE id = ? AND student_id = ?'
    );
    $statement->execute([(int) $notificationId, (int) $student['id']]);
    if ($statement->rowCount() === 0) {
        $exists = $pdo->prepare('SELECT id FROM notifications WHERE id = ? AND student_id = ? LIMIT 1');
        $exists->execute([(int) $notificationId, (int) $student['id']]);
        if ($exists->fetchColumn() === false) {
            sendResponse(404, null, 'Notification not found.');
        }
    }
    sendResponse(200, ['notificationId' => (int) $notificationId, 'isRead' => true]);
} catch (Throwable $exception) {
    error_log('KasMate Android notification update failed: ' . $exception->getMessage());
    sendResponse(503, null, 'The notification could not be updated.');
}
