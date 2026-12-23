package ru.zhdreis.server.repo;

import org.springframework.http.HttpStatus;
import org.springframework.web.bind.annotation.ResponseStatus;

/** 404: неизвестный раздел или запись не найдена. */
@ResponseStatus(HttpStatus.NOT_FOUND)
public class NotFoundException extends RuntimeException {
    NotFoundException(String message) {
        super(message);
    }
}
