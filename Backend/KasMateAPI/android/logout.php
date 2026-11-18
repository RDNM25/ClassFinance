<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to sign out.');
}

$input = readJsonInput();
$installationId = trim((string) ($input['installationId'] ?? ''));

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    if ($installationId !== '') {
        $pdo->prepare('DELETE FROM student_push_tokens WHERE student_id = ? AND token_hash = ?')
            ->execute([(int) $student['id'], hash('sha256', $installationId)]);
    }
    $statement = $pdo->prepare('DELETE FROM student_tokens WHERE token_hash = ?');
    $statement->execute([$student['_token_hash']]);
    sendResponse(200, ['message' => 'Signed out.']);
} catch (Throwable $exception) {
    error_log('KasMate Android logout failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Sign out is temporarily unavailable.');
}
