<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to create a student.');
}

$input = readJsonInput();
$nama = trim((string) ($input['nama'] ?? $input['name'] ?? ''));
$nis = trim((string) ($input['nis'] ?? ''));
$owed = filter_var($input['owed'] ?? 0, FILTER_VALIDATE_INT);
$classId = null;
if (array_key_exists('classId', $input) && $input['classId'] !== null && $input['classId'] !== '') {
    $classId = filter_var($input['classId'], FILTER_VALIDATE_INT);
}
$textLength = static fn(string $value): int => function_exists('mb_strlen') ? mb_strlen($value, 'UTF-8') : strlen($value);

if ($nama === '' || $textLength($nama) > 255) {
    sendResponse(400, null, 'Student name is required and must be at most 255 characters.');
}
if ($nis !== '' && $textLength($nis) > 50) {
    sendResponse(400, null, 'Student number must be at most 50 characters.');
}
if ($owed === false || $owed < 0) {
    sendResponse(400, null, 'Owed amount must be a non-negative integer.');
}
if ($classId === false || ($classId !== null && $classId < 1)) {
    sendResponse(400, null, 'Class ID must be a positive integer.');
}

try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    $role = strtolower((string) ($user['role'] ?? ''));
    $isAdmin = in_array($role, ['admin', 'bendahara'], true);
    $isTeacher = in_array($role, ['wali_kelas', 'walikelas'], true);
    if (!$isAdmin && !$isTeacher) {
        sendResponse(403, null, 'This account cannot create students.');
    }

    if ($classId !== null) {
        if ($isTeacher && (int) ($user['class_id'] ?? 0) !== $classId) {
            sendResponse(403, null, 'Teachers can only add students to their own class.');
        }
        $classStatement = $pdo->prepare('SELECT id FROM classes WHERE id = ?');
        $classStatement->execute([$classId]);
        if ($classStatement->fetchColumn() === false) {
            sendResponse(404, null, 'Class not found.');
        }
    }

    if ($classId === null) {
        $statement = $pdo->prepare('INSERT INTO students (nama, nis, owed) VALUES (?, ?, ?)');
        $statement->execute([$nama, $nis === '' ? null : $nis, $owed]);
    } else {
        $statement = $pdo->prepare('INSERT INTO students (nama, nis, owed, class_id) VALUES (?, ?, ?, ?)');
        $statement->execute([$nama, $nis === '' ? null : $nis, $owed, $classId]);
    }

    sendResponse(201, [
        'id' => (int) $pdo->lastInsertId(),
        'nama' => $nama,
        'nis' => $nis,
        'classId' => $classId,
        'owed' => $owed,
    ]);
} catch (PDOException $exception) {
    error_log('KasMate API student creation database error: ' . $exception->getMessage());
    sendResponse(503, null, 'Student creation is temporarily unavailable.');
} catch (Throwable $exception) {
    error_log('KasMate API student creation failed: ' . $exception->getMessage());
    sendResponse(500, null, 'The student could not be created.');
}
