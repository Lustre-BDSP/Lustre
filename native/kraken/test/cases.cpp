// cases <data folder> [apart]   (apart: every case in a process of its own, so a crash is one wrong case)
// The small test files through the decoder that is linked in: whole blocks, and lists by themselves (SPEC.md, "The functions"). Every buffer is
// exactly as large as it is said to be, so under an address checker a step outside is found. rc 0 only when every case is right.
#include "common.h"
#include <memory>
#include <sys/wait.h>
#include <unistd.h>
extern "C" int32_t lustre_kraken(const uint8_t *block, uint32_t length, uint8_t *to, uint32_t size);
extern "C" int32_t lustre_kraken_list(const uint8_t *from, uint32_t length, uint8_t *to, uint32_t room, uint32_t *used, uint32_t *size);
static std::unique_ptr<uint8_t[]> exact(const std::vector<uint8_t> &d) { std::unique_ptr<uint8_t[]> p(new uint8_t[d.size()]); if (!d.empty()) memcpy(p.get(), d.data(), d.size()); return p; }
int main(int c, char **v) {
  if (c < 2) return 2;
  long bad = 0; bool apart = c > 2 && !strcmp(v[2], "apart");
  for (std::string name : {"real_lists.test", "made_lists.test", "real_blocks.test", "made_blocks.test"}) { bool list = name.find("lists") != std::string::npos; long wrong = 0, n = 0;
    for (auto &t : cases(std::string(v[1]) + "/" + name)) { n++;
      if (apart) { fflush(stdout); pid_t p = fork(); int s; if (p) { waitpid(p, &s, 0); if (WIFSIGNALED(s)) printf("%s: %s: DIED, signal %d\n", name.c_str(), t.name.c_str(), WTERMSIG(s)); if (s) wrong++; continue; } alarm(60); }
      std::unique_ptr<uint8_t[]> in = exact(t.in), out(new uint8_t[t.size]); uint32_t used = 0, size = 0; int32_t r;
      if (list) { r = lustre_kraken_list(in.get(), (uint32_t)t.in.size(), out.get(), t.size, &used, &size); if (!r && !t.refuse && (used != t.in.size() || size != t.size)) r = 3; }
      else r = lustre_kraken(in.get(), (uint32_t)t.in.size(), out.get(), t.size);
      const char *what = 0; if (t.refuse) { if (!r) what = "taken, has to be refused"; } else if (r) what = "refused, has to be taken"; else if (t.size && memcmp(out.get(), t.out.data(), t.size)) what = "other bytes";
      if (what) { wrong++; size_t at = 0; if (!t.refuse && !r) while (out[at] == t.out[at]) at++; printf("%s: %s: %s%s\n", name.c_str(), t.name.c_str(), what, !t.refuse && !r ? (", first at " + std::to_string(at)).c_str() : ""); }
      if (apart) { fflush(stdout); _exit(what ? 1 : 0); } }
    printf("%-18s %4ld cases, %ld wrong\n", name.c_str(), n, wrong); bad += wrong; }
  return bad ? 1 : 0; }
