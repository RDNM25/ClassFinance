<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to create a class.');
}

$input = readJsonInput();
$name = trim((string) ($input['name'] ?? ''));
$schoolName = trim((string) ($input['schoolName'] ?? $input['school'] ?? ''));
$academicYear = trim((string) ($input['academicYear'] ?? ''));
$textLength = static fn(string $value): int => function_exists('mb_strlen') ? mb_strlen($value, 'UTF-8') : strlen($value);

if ($name === '' || $textLength($name) > 150) {
    sendResponse(400, null, 'Class name is required and must be at most 150 characters.');
}
if ($textLength($schoolName) > 255) {
    sendResponse(400, null, 'School name must be at most 255 characters.');
}
if ($academicYear === '' || $textLength($academicYear) > 20) {
    sendResponse(400, null, 'Academic year is required and must be at most 20 characters.');
}

try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    $role = strtolower((string) ($user['role'] ?? ''));
    $isTeacher = in_array($role, ['wali_kelas', 'walikelas'], true);
    $canCreateClass = $isTeacher || in_array($role, ['admin', 'bendahara'], true);
    if (!$canCreateClass) {
        sendResponse(403, null, 'This account cannot create classes.');
    }

    $existing = $pdo->prepare('SELECT id FROM classes WHERE name = ? AND academic_year = ? LIMIT 1');
    $existing->execute([$name, $academicYear]);
    if ($existing->fetchColumn() !== false) {
        sendResponse(409, null, 'A class with this name already exists for that academic year.');
    }

    $pdo->beginTransaction();
    if ($isTeacher) {
        $teacherStatement = $pdo->prepare('SELECT class_id FROM users WHERE id = ? FOR UPDATE');
        $teacherStatement->execute([(int) $user['id']]);
        $currentClassId = $teacherStatement->fetchColumn();
        if ($currentClassId !== null && $currentClassId !== false) {
            $pdo->rollBack();
            sendResponse(409, null, 'This teacher is already assigned to a class.');
        }
    }

    $statement = $pdo->prepare('INSERT INTO classes (name, school_name, academic_year) VALUES (?, ?, ?)');
    $statement->execute([$name, $schoolName === '' ? null : $schoolName, $academicYear]);
    $classId = (int) $pdo->lastInsertId();

    if ($isTeacher) {
        $assignment = $pdo->prepare('UPDATE users SET class_id = ? WHERE id = ? AND class_id IS NULL');
        $assignment->execute([$classId, (int) $user['id']]);
        if ($assignment->rowCount() !== 1) {
            $pdo->rollBack();
            sendResponse(409, null, 'This teacher is already assigned to a class.');
        }
    }

    $pdo->commit();
    sendResponse(201, [
        'id' => $classId,
        'name' => $name,
        'schoolName' => $schoolName,
        'academicYear' => $academicYear,
        'teacherId' => $isTeacher ? (int) $user['id'] : null,
    ]);
} catch (PDOException $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate API class creation database error: ' . $exception->getMessage());
    sendResponse(503, null, 'Class creation is temporarily unavailable.');
} catch (Throwable $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate API class creation failed: ' . $exception->getMessage());
    sendResponse(500, null, 'The class could not be created.');
}
