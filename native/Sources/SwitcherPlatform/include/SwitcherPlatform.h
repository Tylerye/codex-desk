#ifndef SWITCHER_PLATFORM_H
#define SWITCHER_PLATFORM_H
#include <stddef.h>
#include <stdint.h>
// Platform primitives only; account policy is implemented in Swift.
uint32_t switcher_restrict_path(const char *utf8_path, int directory);
uint32_t switcher_atomic_write(const char *utf8_path, const void *bytes, size_t count);
uint32_t switcher_checked_write(const char *path, const void *bytes, size_t count,
                                const void *expected, size_t length, int present);
int switcher_digest(const void *bytes, size_t count, unsigned char *output);
uint32_t switcher_file_status(const char *path);
uint32_t switcher_remove_empty(const char *path);
uint32_t switcher_pending_children(const char *path, int erase);
uint32_t switcher_probe_delete(const char *path);
uint32_t switcher_move(const char *from, const char *to);
void *switcher_lock(const char *path);
void switcher_unlock(void *handle);
uint32_t switcher_check_path(const char *utf8_path);
#endif
