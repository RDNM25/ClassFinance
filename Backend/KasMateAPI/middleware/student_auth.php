<?php
function requireStudentAuth(PDO $pdo): array
{
    $headers = function_exists('getallheaders') ? getallheaders() : [];
    $authHeader = '';
    foreach ($headers as $name => $value) {
        if (strtolower($name) === 'authorization') {
            $authHeader = (string) $value;
            break;
        }
    }
    $authHeader = $authHeader ?: (string) ($_SERVER['HTTP_AUTHORIZATION'] ?? '');

    if (strncasecmp($authHeader, 'Bearer ', 7) !== 0) {
        sendResponse(401, null, 'Missing access token.');
    }

    $token = trim(substr($authHeader, 7));
    if ($token === '') {
        sendResponse(401, null, 'Missing access token.');
    }

    $statement = $pdo->prepare(
        'SELECT s.id, s.nama, s.nis, s.class_id, s.saldo_titipan,
                st.expires_at AS session_expires_at,
                c.name AS class_name, c.academic_year
         FROM student_tokens st
         JOIN students s ON s.id = st.student_id
         LEFT JOIN classes c ON c.id = s.class_id
         WHERE st.token_hash = ? AND st.expires_at > NOW()
         LIMIT 1'
    );
    $statement->execute([hash('sha256', $token)]);
    $student = $statement->fetch();
    if (!$student) {
        sendResponse(401, null, 'Invalid or expired student access token.');
    }

    $student['_token_hash'] = hash('sha256', $token);
    return $student;
}
