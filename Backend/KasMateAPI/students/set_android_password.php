<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to set a student Android password.');
}

$input = readJsonInput();
$studentId = filter_var($input['studentId'] ?? null, FILTER_VALIDATE_INT);
$password = (string) ($input['password'] ?? '');
if ($studentId === false || $studentId === null || $studentId < 1) {
    sendResponse(400, null, 'A positive studentId is required.');
}
if (strlen($password) < 8 || strlen($password) > 72) {
    sendResponse(400, null, 'Password must be between 8 and 72 bytes long.');
}

try {
    $pdo = getDb();
    $staff = requireAuth($pdo);
    $role = strtolower((string) ($staff['role'] ?? ''));
    $isAdmin = in_array($role, ['admin', 'bendahara'], true);
    $isTeacher = in_array($role, ['wali_kelas', 'walikelas'], true);
    if (!$isAdmin && !$isTeacher) {
        sendResponse(403, null, 'This account cannot set student passwords.');
    }

    $pdo->beginTransaction();
    $studentStatement = $pdo->prepare('SELECT id, class_id FROM students WHERE id = ? FOR UPDATE');
    $studentStatement->execute([$studentId]);
    $student = $studentStatement->fetch();
    if (!$student) {
        $pdo->rollBack();
        sendResponse(404, null, 'Student not found.');
    }
    if ($isTeacher && (!isset($staff['class_id']) || (int) $student['class_id'] !== (int) $staff['class_id'])) {
        $pdo->rollBack();
        sendResponse(403, null, 'Teachers can only set passwords for students in their assigned class.');
    }

    $update = $pdo->prepare('UPDATE students SET android_password_hash = ? WHERE id = ?');
    $update->execute([password_hash($password, PASSWORD_DEFAULT), $studentId]);
    $pdo->prepare('DELETE FROM student_tokens WHERE student_id = ?')->execute([$studentId]);
    $pdo->prepare('DELETE FROM student_push_tokens WHERE student_id = ?')->execute([$studentId]);
    $pdo->commit();

    sendResponse(200, ['studentId' => (int) $studentId, 'androidAccessEnabled' => true]);
} catch (Throwable $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate student Android password update failed: ' . $exception->getMessage());
    sendResponse(503, null, 'The student Android password could not be saved.');
}
