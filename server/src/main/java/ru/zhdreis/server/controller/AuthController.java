package ru.zhdreis.server.controller;

import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.web.bind.annotation.*;

import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.Map;

/**
 * Вход пользователя: POST /api/auth/login { "login": "...", "password": "..." }.
 * Пара проверяется по таблице "user" в БД (пароль сравнивается как SHA-256),
 * никаких ролей/пользователей PostgreSQL здесь нет и не появляется.
 * Успех  → { "id", "login", "roleCode", "roleName" }
 * Провал → 401 { "message": "Неверный логин или пароль" }
 */
@RestController
@RequestMapping("/api/auth")
public class AuthController {

    private final JdbcTemplate jdbc;

    public AuthController(JdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    @PostMapping("/login")
    public Map<String, Object> login(@RequestBody Map<String, String> body) {
        String login = body.getOrDefault("login", "").trim();
        String password = body.getOrDefault("password", "");
        if (login.isEmpty() || password.isEmpty())
            throw new IllegalArgumentException("Укажите логин и пароль");

        String hash = sha256(password);

        var found = jdbc.queryForList(
                """
                SELECT u.id, u.login, u.role_code, r.name AS role_name
                  FROM "user" u
                  JOIN user_role r ON r.code = u.role_code
                 WHERE u.login = ? AND u."password" = ?
                """,
                login, hash);

        if (found.isEmpty())
            throw new UnauthorizedException("Неверный логин или пароль");

        var row = found.get(0);
        return Map.of(
                "id", row.get("id"),
                "login", row.get("login"),
                "roleCode", row.get("role_code"),
                "roleName", row.get("role_name"));
    }

    /** SHA-256(hex) — та же схема хранения, что в create_course_table.sql. */
    static String sha256(String s) {
        try {
            MessageDigest md = MessageDigest.getInstance("SHA-256");
            return HexFormat.of().formatHex(md.digest(s.getBytes(java.nio.charset.StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException("SHA-256 недоступен", e);
        }
    }
}
