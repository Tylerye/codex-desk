#include "SwitcherPlatform.h"
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <sddl.h>
#include <bcrypt.h>

int switcher_digest(const void *bytes, size_t count, unsigned char *output) {
    BCRYPT_ALG_HANDLE algorithm = NULL;
    if (count > UINT32_MAX || BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, NULL, 0) < 0) return 0;
    NTSTATUS result = BCryptHash(algorithm, NULL, 0, (PUCHAR)bytes, (ULONG)count, output, 32);
    BCryptCloseAlgorithmProvider(algorithm, 0);
    return result >= 0;
}
#include <aclapi.h>
#include <objbase.h>
#include <wchar.h>
#include <stdlib.h>
#include <string.h>

static wchar_t *wide_path(const char *path) {
    int count = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path, -1, NULL, 0);
    if (!count) return NULL;
    wchar_t *result = calloc((size_t)count, sizeof(wchar_t));
    if (!result) { SetLastError(ERROR_OUTOFMEMORY); return NULL; }
    if (!MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path, -1, result, count)) { free(result); return NULL; }
    return result;
}

static DWORD check_path(const wchar_t *path) {
    DWORD size = GetFullPathNameW(path, 0, NULL, NULL);
    if (!size) return GetLastError();
    wchar_t *full = calloc((size_t)size + 1, sizeof(wchar_t));
    if (!full) return ERROR_OUTOFMEMORY;
    if (!GetFullPathNameW(path, size, full, NULL)) { DWORD error = GetLastError(); free(full); return error; }
    DWORD error = ERROR_SUCCESS;
    size_t length = wcslen(full);
    for (size_t i = 3; i <= length; i++) {
        if (full[i] != L'\\' && full[i] != L'/' && full[i] != L'\0') continue;
        wchar_t delimiter = full[i]; full[i] = L'\0';
        DWORD attributes = GetFileAttributesW(full);
        if (attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_REPARSE_POINT)) error = ERROR_REPARSE_TAG_INVALID;
        full[i] = delimiter;
        if (error) break;
    }
    free(full); return error;
}

static DWORD private_descriptor(PSECURITY_DESCRIPTOR *descriptor, int directory) {
    HANDLE token = NULL;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return GetLastError();
    DWORD count = 0;
    GetTokenInformation(token, TokenUser, NULL, 0, &count);
    TOKEN_USER *user = malloc(count);
    if (!user) { CloseHandle(token); return ERROR_OUTOFMEMORY; }
    if (!GetTokenInformation(token, TokenUser, user, count, &count)) {
        DWORD error = GetLastError(); free(user); CloseHandle(token); return error;
    }
    LPWSTR sid = NULL;
    if (!ConvertSidToStringSidW(user->User.Sid, &sid)) {
        DWORD error = GetLastError(); free(user); CloseHandle(token); return error;
    }
    wchar_t sddl[256];
    swprintf(sddl, 256, directory ? L"D:P(A;OICI;FA;;;%ls)" : L"D:P(A;;FA;;;%ls)", sid);
    DWORD error = ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SDDL_REVISION_1, descriptor, NULL)
        ? ERROR_SUCCESS : GetLastError();
    LocalFree(sid); free(user); CloseHandle(token); return error;
}

uint32_t switcher_file_status(const char *name) {
    wchar_t *path = wide_path(name);
    if (!path) return ERROR_INVALID_NAME;
    DWORD error = check_path(path);
    if (!error && GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) error = GetLastError();
    free(path);
    return error;
}

uint32_t switcher_remove_empty(const char *name) {
    wchar_t *path = wide_path(name);
    if (!path) return ERROR_INVALID_NAME;
    DWORD error = check_path(path);
    if (!error && !RemoveDirectoryW(path)) error = GetLastError();
    free(path);
    return error;
}

// Probe every entry before staging a removal. A locked descendant must fail before any unlink.
// Only used for an unregistered login directory whose receipt was checked
// under both store locks. Pin each directory against rename while descending.
static DWORD pending_children(wchar_t *path, size_t len, unsigned depth, int erase) {
    if (depth > 128 || len + 3 >= 32767) return ERROR_FILENAME_EXCED_RANGE;
    // Reserve delete access on the root before touching any child or ownership marker.
    // A directory handle without FILE_SHARE_DELETE must leave the entire receipt intact.
    HANDLE parent = CreateFileW(path, FILE_READ_ATTRIBUTES | (depth == 0 ? DELETE : 0), FILE_SHARE_READ | FILE_SHARE_WRITE,
        NULL, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (parent == INVALID_HANDLE_VALUE) return GetLastError();
    BY_HANDLE_FILE_INFORMATION info;
    DWORD error = 0;
    if (!GetFileInformationByHandle(parent, &info)) error = GetLastError();
    else if ((info.dwFileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_DIRECTORY)) != FILE_ATTRIBUTE_DIRECTORY)
        error = ERROR_ACCESS_DENIED;
    WIN32_FIND_DATAW entry;
    HANDLE search = INVALID_HANDLE_VALUE;
    if (!error) {
        wcscpy_s(path + len, 32768 - len, L"\\*");
        search = FindFirstFileW(path, &entry);
        if (search == INVALID_HANDLE_VALUE && GetLastError() != ERROR_FILE_NOT_FOUND) error = GetLastError();
    }
    if (search != INVALID_HANDLE_VALUE) {
        do {
            const wchar_t *name = entry.cFileName;
            if (!wcscmp(name,L".") || !wcscmp(name,L"..") || (!depth && !_wcsicmp(name,L".desk-owner"))) continue;
            size_t end = len + 1 + wcslen(name);
            if (end >= 32767) { error = ERROR_FILENAME_EXCED_RANGE; break; }
            if (entry.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) { error = ERROR_ACCESS_DENIED; break; }
            wcscpy_s(path + len + 1, 32768 - len - 1, name);
            if (entry.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
                error = pending_children(path, end, depth + 1, erase);
                if (error) break;
            }
            HANDLE file = CreateFileW(path, DELETE | FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                NULL, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
            if (file == INVALID_HANDLE_VALUE) { error = GetLastError(); break; }
            if (!GetFileInformationByHandle(file, &info)) error = GetLastError();
            else if (info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) error = ERROR_ACCESS_DENIED;
            else if (erase) {
                // Ignore read-only only for this deletion. Never chmod the target of a hard link.
                if (info.dwFileAttributes & FILE_ATTRIBUTE_READONLY) {
                    FILE_DISPOSITION_INFO_EX ex = {FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE};
                    if (!SetFileInformationByHandle(file, FileDispositionInfoEx, &ex, sizeof(ex))) error = GetLastError();
                } else {
                    FILE_DISPOSITION_INFO disposition = {TRUE};
                    if (!SetFileInformationByHandle(file, FileDispositionInfo, &disposition, sizeof(disposition))) error = GetLastError();
                }
            }
            CloseHandle(file);
            if (error) break;
        } while (FindNextFileW(search, &entry));
        if (!error && GetLastError() != ERROR_NO_MORE_FILES) error = GetLastError();
        FindClose(search);
    }
    path[len] = 0;
    CloseHandle(parent);
    return error;
}

uint32_t switcher_pending_children(const char *name, int erase) {
    wchar_t *raw = wide_path(name);
    if (!raw) return ERROR_INVALID_NAME;
    DWORD error = check_path(raw);
    wchar_t *path = calloc(32768, sizeof(wchar_t));
    if (!path) error = ERROR_OUTOFMEMORY;
    if (!error) {
        wcscpy_s(path, 32768, L"\\\\?\\");
        DWORD len = GetFullPathNameW(raw, 32764, path + 4, NULL);
        if (len < 4 || len >= 32764 || path[5] != L':' || path[6] != L'\\') error = ERROR_INVALID_NAME;
        else {
            if (path[len+3] == L'\\') path[--len+4] = 0;
            error = pending_children(path, len + 4, 0, erase);
        }
    }
    free(raw); free(path);
    return error;
}

uint32_t switcher_probe_delete(const char *name) {
    wchar_t *path = wide_path(name);
    if (!path) return ERROR_INVALID_NAME;
    DWORD error = check_path(path);
    if (!error) {
        HANDLE file = CreateFileW(path, DELETE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            NULL, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
        if (file == INVALID_HANDLE_VALUE) error = GetLastError();
        else CloseHandle(file);
    }
    free(path); return error;
}

uint32_t switcher_move(const char *from, const char *to) {
    wchar_t *src = wide_path(from), *dst = wide_path(to);
    DWORD error = src && dst ? check_path(src) : ERROR_INVALID_NAME;
    if (!error) error = check_path(dst);
    if (!error && !MoveFileExW(src, dst, MOVEFILE_WRITE_THROUGH)) error = GetLastError();
    free(src); free(dst); return error;
}

// Exclusive across sessions. Never open or remove a pre-existing file.
void *switcher_lock(const char *name) {
    wchar_t *path = wide_path(name);
    if (!path) return NULL;
    HANDLE h = check_path(path) ? INVALID_HANDLE_VALUE :
        CreateFileW(path, DELETE, 0, NULL, CREATE_NEW, FILE_FLAG_DELETE_ON_CLOSE, NULL);
    free(path);
    return h == INVALID_HANDLE_VALUE ? NULL : h;
}
void switcher_unlock(void *handle) { CloseHandle(handle); }

uint32_t switcher_check_path(const char *utf8_path) {
    wchar_t *path = wide_path(utf8_path);
    if (!path) return GetLastError();
    DWORD error = check_path(path); free(path); return error;
}

uint32_t switcher_restrict_path(const char *utf8_path, int directory) {
    wchar_t *path = wide_path(utf8_path);
    if (!path) return GetLastError();
    DWORD error = check_path(path);
    PSECURITY_DESCRIPTOR descriptor = NULL;
    if (!error) error = private_descriptor(&descriptor, directory);
    if (!error && !SetFileSecurityW(path, DACL_SECURITY_INFORMATION | PROTECTED_DACL_SECURITY_INFORMATION, descriptor)) error = GetLastError();
    if (descriptor) LocalFree(descriptor);
    free(path); return error;
}

// Compare after flushing the replacement, holding out in-place writers during comparison.
static DWORD compare_file(const wchar_t *path, const void *expected, size_t length, HANDLE *held) {
    *held = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL, OPEN_EXISTING,
                        FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (*held == INVALID_HANDLE_VALUE) return GetLastError();
    LARGE_INTEGER size;
    if (!GetFileSizeEx(*held, &size) || (ULONGLONG)size.QuadPart != length) return ERROR_REVISION_MISMATCH;
    unsigned char buffer[4096];
    for (size_t offset = 0; offset < length;) {
        DWORD n = (DWORD)(length-offset > sizeof(buffer) ? sizeof(buffer) : length-offset), got = 0;
        if (!ReadFile(*held, buffer, n, &got, NULL) || got != n ||
            memcmp(buffer, (const char *)expected+offset, n)) return ERROR_REVISION_MISMATCH;
        offset += n;
    }
    return ERROR_SUCCESS;
}

uint32_t switcher_atomic_write(const char *utf8_path, const void *bytes, size_t count) {
    return switcher_checked_write(utf8_path, bytes, count, NULL, 0, -1);
}

uint32_t switcher_checked_write(const char *utf8_path, const void *bytes, size_t count,
                                const void *expected, size_t length, int present) {
    wchar_t *path = wide_path(utf8_path);
    if (!path) return GetLastError();
    DWORD error = check_path(path);
    PSECURITY_DESCRIPTOR descriptor = NULL;
    if (!error) error = private_descriptor(&descriptor, 0);
    wchar_t *temporary = NULL;
    HANDLE file = INVALID_HANDLE_VALUE;
    if (!error) {
        GUID id; HRESULT result = CoCreateGuid(&id);
        if (FAILED(result)) error = ERROR_GEN_FAILURE;
        else {
            size_t size = wcslen(path) + 64;
            temporary = calloc(size, sizeof(wchar_t));
            if (!temporary) error = ERROR_OUTOFMEMORY;
            else {
                swprintf(temporary, size, L"%ls.switcher-%08lx%04x%04x%02x%02x%02x%02x%02x%02x%02x%02x.tmp", path,
                    id.Data1, id.Data2, id.Data3, id.Data4[0], id.Data4[1], id.Data4[2], id.Data4[3], id.Data4[4], id.Data4[5], id.Data4[6], id.Data4[7]);
                SECURITY_ATTRIBUTES security = { sizeof(security), descriptor, FALSE };
                file = CreateFileW(temporary, GENERIC_WRITE, 0, &security, CREATE_NEW, FILE_ATTRIBUTE_NORMAL | FILE_FLAG_WRITE_THROUGH, NULL);
                if (file == INVALID_HANDLE_VALUE) error = GetLastError();
            }
        }
    }
    if (!error) {
        size_t offset = 0;
        while (offset < count) {
            DWORD requested = (DWORD)((count - offset) > MAXDWORD ? MAXDWORD : count - offset), written = 0;
            if (!WriteFile(file, (const char *)bytes + offset, requested, &written, NULL) || !written) { error = GetLastError(); if (!error) error = ERROR_WRITE_FAULT; break; }
            offset += written;
        }
        if (!error && !FlushFileBuffers(file)) error = GetLastError();
    }
    if (file != INVALID_HANDLE_VALUE) { if (!CloseHandle(file) && !error) error = GetLastError(); }
    HANDLE held = INVALID_HANDLE_VALUE;
    if (!error) error = check_path(path);
    if (!error && present == 1) error = compare_file(path, expected, length, &held);
    // MoveFileEx requires the destination handle to be closed on Windows.
    if (held != INVALID_HANDLE_VALUE) CloseHandle(held);
    DWORD flags = MOVEFILE_WRITE_THROUGH | (present == 0 ? 0 : MOVEFILE_REPLACE_EXISTING);
    if (!error && !MoveFileExW(temporary, path, flags)) error = GetLastError();
    if (temporary) { if (error) DeleteFileW(temporary); free(temporary); }
    if (descriptor) LocalFree(descriptor);
    free(path); return error;
}
#else
uint32_t switcher_restrict_path(const char *path, int directory) { (void)path; (void)directory; return 0; }
uint32_t switcher_atomic_write(const char *path, const void *bytes, size_t count) { (void)path; (void)bytes; (void)count; return 0; }
uint32_t switcher_check_path(const char *path) { (void)path; return 0; }
#endif
