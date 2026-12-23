package ru.zhdreis.server.controller;

import org.springframework.http.HttpStatus;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import ru.zhdreis.server.repo.EntityRepository;
import ru.zhdreis.server.repo.TableRegistry;

import java.util.List;
import java.util.Map;

/**
 * Единый универсальный CRUD-контроллер над всеми таблицами БД.
 * Работает через EntityRepository — тонкую обёртку над JDBC, которая
 * формирует SQL по конфигурации таблицы из TableRegistry.
 *
 * Маршруты полностью совпадают со спецификацией API.md клиента:
 *   GET    /api/{entity}      — список
 *   POST   /api/{entity}      — создать
 *   PUT    /api/{entity}/{id} — изменить
 *   DELETE /api/{entity}/{id} — удалить
 */
@RestController
@RequestMapping("/api")
public class EntityController {

    private final EntityRepository repo;

    public EntityController(EntityRepository repo) {
        this.repo = repo;
    }

    @GetMapping("/{entity}")
    public List<Map<String, Object>> list(@PathVariable String entity) {
        return repo.findAll(TableRegistry.require(entity));
    }

    @PostMapping("/{entity}")
    public ResponseEntity<Map<String, Object>> create(@PathVariable String entity,
                                                      @RequestBody Map<String, Object> body) {
        Map<String, Object> created = repo.insert(TableRegistry.requireWritable(entity), body);
        return ResponseEntity.status(HttpStatus.CREATED).body(created);
    }

    @PutMapping("/{entity}/{id}")
    public Map<String, Object> update(@PathVariable String entity, @PathVariable int id,
                                      @RequestBody Map<String, Object> body) {
        return repo.update(TableRegistry.requireWritable(entity), id, body);
    }

    @DeleteMapping("/{entity}/{id}")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    public void delete(@PathVariable String entity, @PathVariable int id) {
        repo.delete(TableRegistry.requireWritable(entity), id);
    }
}
