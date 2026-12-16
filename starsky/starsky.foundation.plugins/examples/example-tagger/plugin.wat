;; Example Starsky plugin, hand written WebAssembly text format.
;; Suggests the tag "needs-review" for photos that have no tags yet and
;; "already-tagged" for photos that do. It reads the JSON event that the host passes in.
;;
;; Build plugin.wasm from this file:   wasm-tools parse plugin.wat -o plugin.wasm
;;                                or:   wat2wasm plugin.wat -o plugin.wasm
;;
;; Contract (see documentation/docs/advanced-options/plugins.md):
;;   export memory "memory"
;;   export "alloc"(size) -> ptr            host copies the event JSON to ptr
;;   export "suggest_tags"(ptr, len) -> i64  (outPtr << 32) | outLen, UTF-8 JSON result
;; There are no imports: the sandbox gives a plugin no host functions at all.
(module
  (memory (export "memory") 1)

  ;; read-only data: two canned results and the pattern we look for in the event
  (data (i32.const 1024) "{\"schemaVersion\":1,\"tags\":[\"needs-review\"]}")
  (data (i32.const 1100) "{\"schemaVersion\":1,\"tags\":[\"already-tagged\"]}")
  (data (i32.const 1200) "\"tags\":[]")

  ;; bump allocator, the heap starts after the static data. A new instance is created
  ;; for every event, so nothing is ever freed.
  (global $heap (mut i32) (i32.const 4096))

  (func (export "alloc") (param $size i32) (result i32)
    (local $ptr i32)
    (local.set $ptr (global.get $heap))
    (global.set $heap (i32.add (global.get $heap) (local.get $size)))
    ;; one page = 65536 bytes, trap instead of writing outside of it
    (if (i32.gt_u (global.get $heap) (i32.const 65536)) (then unreachable))
    (local.get $ptr))

  ;; 1 when the pattern at 1200 (9 bytes) occurs in [ptr, ptr+len)
  (func $contains (param $ptr i32) (param $len i32) (result i32)
    (local $i i32)
    (local $j i32)
    (block $done
      (loop $outer
        (br_if $done (i32.gt_s (i32.add (local.get $i) (i32.const 9)) (local.get $len)))
        (local.set $j (i32.const 0))
        (block $mismatch
          (loop $inner
            (br_if $mismatch
              (i32.ne
                (i32.load8_u (i32.add (i32.add (local.get $ptr) (local.get $i)) (local.get $j)))
                (i32.load8_u (i32.add (i32.const 1200) (local.get $j)))))
            (local.set $j (i32.add (local.get $j) (i32.const 1)))
            (br_if $inner (i32.lt_u (local.get $j) (i32.const 9)))
            (return (i32.const 1))))
        (local.set $i (i32.add (local.get $i) (i32.const 1)))
        (br $outer)))
    (i32.const 0))

  (func (export "suggest_tags") (param $ptr i32) (param $len i32) (result i64)
    (if (result i64) (call $contains (local.get $ptr) (local.get $len))
      (then (i64.or (i64.shl (i64.const 1024) (i64.const 32)) (i64.const 43)))
      (else (i64.or (i64.shl (i64.const 1100) (i64.const 32)) (i64.const 45)))))
)
