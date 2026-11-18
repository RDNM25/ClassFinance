<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to assign a class.');
}

$input = readJsonInput();
$classId = filter_var($input['classId'] ?? null, FILTER_VALIDATE_INT);
$targetIsTeacher = array_key_exists('teacherId', $input);
$targetIsStudent = array_key_exists('studentId', $input);
if ($classId === false || $classId === null || $classId < 1 || $targetIsTeacher === $targetIsStudent) {
    sendResponse(400, null, 'Provide a positive classId and exactly one of teacherId or studentId.');
}
$targetId = filter_var($targetIsTeacher ? $input['teacherId'] : $input['studentId'], FILTER_VALIDATE_INT);
if ($targetId === false || $targetId === null || $targetId < 1) {
    sendResponse(400, null, 'The selected teacherId or studentId must be a positive integer.');
}

try {
    $pdo = getDb();
    $actor = requireAuth($pdo);
    $actorRole = strtolower((string) ($actor['role'] ?? ''));
    $isAdmin = in_array($actorRole, ['admin', 'bendahara'], true);
    $isTeacher = in_array($actorRole, ['wali_kelas', 'walikelas'], true);
    if (!$isAdmin && !$isTeacher) {
        sendResponse(403, null, 'This account cannot assign classes.');
    }
    if ($targetIsTeacher && !$isAdmin) {
        sendResponse(403, null, 'Only Admin or Bendahara accounts can assign teachers to classes.');
    }
    if ($isTeacher) {
        $actorClassId = isset($actor['class_id']) ? (int) $actor['class_id'] : null;
        if ($actorClassId === null || $actorClassId !== $classId) {
            sendResponse(403, null, 'Teachers can only assign students to their own class.');
        }
    }

    $pdo->beginTransaction();
    $classStatement = $pdo->prepare(
        'SELECT id, name, academic_year FROM classes WHERE id = ? FOR UPDATE'
    );
    $classStatement->execute([$classId]);
    $class = $classStatement->fetch();
    if (!$class) {
        $pdo->rollBack();
        sendResponse(404, null, 'Class not found.');
    }

    if ($targetIsTeacher) {
        $targetStatement = $pdo->prepare(
            "SELECT id FROM users WHERE id = ? AND LOWER(role) IN ('wali_kelas', 'walikelas') FOR UPDATE"
        );
        $targetStatement->execute([$targetId]);
        if ($targetStatement->fetchColumn() === false) {
            $pdo->rollBack();
            sendResponse(404, null, 'Teacher account not found.');
        }

        $assignment = $pdo->prepare('UPDATE users SET class_id = ? WHERE id = ?');
        $assignment->execute([$classId, $targetId]);
    } else {
        $targetStatement = $pdo->prepare('SELECT id, class_id FROM students WHERE id = ? FOR UPDATE');
        $targetStatement->execute([$targetId]);
        $student = $targetStatement->fetch();
        if (!$student) {
            $pdo->rollBack();
            sendResponse(404, null, 'Student not found.');
        }
        $studentClassId = $student['class_id'] === null ? null : (int) $student['class_id'];
        if ($isTeacher && $studentClassId !== null && $studentClassId !== $classId) {
            $pdo->rollBack();
            sendResponse(403, null, 'Teachers cannot move a student from another class.');
        }

        $assignment = $pdo->prepare('UPDATE students SET class_id = ? WHERE id = ?');
        $assignment->execute([$classId, $targetId]);
    }

    $pdo->commit();
    sendResponse(200, [
        'studentId' => $targetIsStudent ? (int) $targetId : null,
        'teacherId' => $targetIsTeacher ? (int) $targetId : null,
        'class' => [
            'id' => (int) $class['id'],
            'name' => $class['name'],
            'academicYear' => $class['academic_year'],
        ],
    ]);
} catch (PDOException $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate API class assignment database error: ' . $exception->getMessage());
    sendResponse(503, null, 'The class could not be assigned.');
} catch (Throwable $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate API class assignment failed: ' . $exception->getMessage());
    sendResponse(500, null, 'The class could not be assigned.');
}
