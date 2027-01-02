#include <pthread.h>
#include <stdlib.h>
#include <string.h>
#include <emscripten/threading.h>
typedef int (*callback)(int);
static _Thread_local int tls;
static int counter;
static int add(int a, int b) { return a + b; }
static int call_back(callback cb, int n) { int s = 0; for (int i = 0; i < n; i++) s += cb(i); return s; }
static int count(void) { return ++tls, __atomic_add_fetch(&counter, 1, __ATOMIC_SEQ_CST); }
static int tls_count(void) { return tls; }
static double mix(float a, double b, long long c, void *p) { return a + b + (double)c + *(int *)p; }
struct job { callback cb; int n; int result; };
static void *run(void *p) { struct job *j = p; j->result = call_back(j->cb, j->n); return 0; }
static struct job *start_thread(callback cb, int n, pthread_t *t) { struct job *j = malloc(sizeof *j); j->cb = cb; j->n = n; j->result = -1; if (pthread_create(t, 0, run, j)) j->result = -2; return j; }
static int own_threads(callback cb, int n) { pthread_t t[3]; struct job *j[3]; int s = 0;
  for (int i = 0; i < 3; i++) j[i] = start_thread(cb, n, &t[i]);
  for (int i = 0; i < 3; i++) { if (j[i]->result == -2) return -2; pthread_join(t[i], 0); s += j[i]->result; free(j[i]); } return s; }
struct api { void *add, *call_back, *count, *tls_count, *mix, *own_threads; };
__attribute__((visibility("default"), used)) void side_get_api(struct api *a) { a->add = add; a->call_back = call_back; a->count = count; a->tls_count = tls_count; a->mix = mix; a->own_threads = own_threads; }
