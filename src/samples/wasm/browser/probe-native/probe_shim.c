extern void side_get_api(void *);
void shim_get_api(void *api) { side_get_api(api); }
