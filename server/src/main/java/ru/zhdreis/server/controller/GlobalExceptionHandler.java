package ru.zhdreis.server.controller;

import org.springframework.dao.DataAccessException;
import org.springframework.dao.DataIntegrityViolationException;
import org.springframework.http.HttpStatus;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.ExceptionHandler;
import org.springframework.web.bind.annotation.RestControllerAdvice;

import java.util.Map;

import ru.zhdreis.server.repo.NotFoundException;

/**
 * Все ошибки БД (FK, CHECK, UNIQUE, триггеры) превращаются в понятный
 * JSON {"message": "..."} с корректным HTTP-кодом — как ждёт клиент.
 */
@RestControllerAdvice
class GlobalExceptionHandler {

    @ExceptionHandler(NotFoundException.class)
    ResponseEntity<Map<String, String>> notFound(NotFoundException e) {
        return ResponseEntity.status(HttpStatus.NOT_FOUND).body(Map.of("message", e.getMessage()));
    }

    @ExceptionHandler(DataIntegrityViolationException.class)
    ResponseEntity<Map<String, String>> integrity(DataIntegrityViolationException e) {
        return ResponseEntity.status(HttpStatus.CONFLICT).body(Map.of("message", rootMessage(e)));
    }

    @ExceptionHandler(DataAccessException.class)
    ResponseEntity<Map<String, String>> dataAccess(DataAccessException e) {
        return ResponseEntity.status(HttpStatus.CONFLICT).body(Map.of("message", rootMessage(e)));
    }

    @ExceptionHandler(UnsupportedOperationException.class)
    ResponseEntity<Map<String, String>> forbidden(UnsupportedOperationException e) {
        return ResponseEntity.status(HttpStatus.FORBIDDEN).body(Map.of("message", e.getMessage()));
    }

    @ExceptionHandler(IllegalArgumentException.class)
    ResponseEntity<Map<String, String>> badRequest(IllegalArgumentException e) {
        return ResponseEntity.badRequest().body(Map.of("message", e.getMessage()));
    }

    private static String rootMessage(Exception e) {
        // У Spring ошибки многослойные; пользователю нужен текст от PostgreSQL.
        Throwable t = e;
        while (t.getCause() != null) t = t.getCause();
        return t.getMessage() == null ? e.getMessage() : t.getMessage();
    }
}
