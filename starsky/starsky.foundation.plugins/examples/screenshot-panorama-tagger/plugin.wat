;; Example Starsky plugin: tags "screenshot" and "panorama" from the import event.
;;   screenshot: the file name contains "screenshot" (any case)
;;   panorama:   imageWidth >= 2.5 * imageHeight
;; It only reads the JSON event (fileName, imageWidth, imageHeight), it needs no image data.
;; The four possible results are static JSON in the data section.
;;
;; Build plugin.wasm:   wasm-tools parse plugin.wat -o plugin.wasm
;;                 or:  wat2wasm plugin.wat -o plugin.wasm
;; Contract and limits: documentation/docs/advanced-options/plugins.md. No imports.
(module
  (memory (export "memory") 1)

  (data (i32.const 1024) "\"imageWidth\":")
  (data (i32.const 1041) "\"imageHeight\":")
  (data (i32.const 1059) "\"fileName\":\"")
  (data (i32.const 1075) "screenshot")
  (data (i32.const 1089) "{\"schemaVersion\":1,\"tags\":[]}")
  (data (i32.const 1122) "{\"schemaVersion\":1,\"tags\":[\"screenshot\"]}")
  (data (i32.const 1167) "{\"schemaVersion\":1,\"tags\":[\"panorama\"]}")
  (data (i32.const 1210) "{\"schemaVersion\":1,\"tags\":[\"screenshot\",\"panorama\"]}")

  ;; bump allocator, a new instance is created for every event
  (global $heap (mut i32) (i32.const 8192))

  (func (export "alloc") (param $size i32) (result i32)
    (local $ptr i32)
    (local.set $ptr (global.get $heap))
    (global.set $heap (i32.add (global.get $heap) (local.get $size)))
    (if (i32.gt_u (global.get $heap) (i32.const 65536)) (then unreachable))
    (local.get $ptr))

  ;; index just after the first occurrence of the pattern at $pat (length $plen) in
  ;; [$ptr, $ptr+$len), or -1
  (func $find (param $ptr i32) (param $len i32) (param $pat i32) (param $plen i32) (result i32)
    (local $i i32)
    (local $j i32)
    (block $notfound
      (loop $outer
        (br_if $notfound (i32.gt_s (i32.add (local.get $i) (local.get $plen)) (local.get $len)))
        (local.set $j (i32.const 0))
        (block $mismatch
          (loop $inner
            (br_if $mismatch
              (i32.ne
                (i32.load8_u (i32.add (i32.add (local.get $ptr) (local.get $i)) (local.get $j)))
                (i32.load8_u (i32.add (local.get $pat) (local.get $j)))))
            (local.set $j (i32.add (local.get $j) (i32.const 1)))
            (br_if $inner (i32.lt_u (local.get $j) (local.get $plen)))
            (return (i32.add (local.get $i) (local.get $plen)))))
        (local.set $i (i32.add (local.get $i) (i32.const 1)))
        (br $outer)))
    (i32.const -1))

  ;; unsigned decimal number at $pos, 0 when there are no digits
  (func $number (param $ptr i32) (param $len i32) (param $pos i32) (result i32)
    (local $n i32)
    (local $c i32)
    (block $done
      (loop $next
        (br_if $done (i32.ge_s (local.get $pos) (local.get $len)))
        (local.set $c (i32.sub (i32.load8_u (i32.add (local.get $ptr) (local.get $pos))) (i32.const 48)))
        (br_if $done (i32.gt_u (local.get $c) (i32.const 9)))
        (local.set $n (i32.add (i32.mul (local.get $n) (i32.const 10)) (local.get $c)))
        ;; a number of this size is not an image dimension, stop before overflow
        (br_if $done (i32.gt_u (local.get $n) (i32.const 100000000)))
        (local.set $pos (i32.add (local.get $pos) (i32.const 1)))
        (br $next)))
    (local.get $n))

  ;; 1 when "screenshot" (case-insensitive) occurs between $start and the closing quote
  (func $name_has_screenshot (param $ptr i32) (param $len i32) (param $start i32) (result i32)
    (local $end i32)
    (local $i i32)
    (local $j i32)
    (local $c i32)
    (local.set $end (local.get $start))
    (block $found_end
      (loop $scan
        (br_if $found_end (i32.ge_s (local.get $end) (local.get $len)))
        (br_if $found_end
          (i32.eq (i32.load8_u (i32.add (local.get $ptr) (local.get $end))) (i32.const 34)))
        (local.set $end (i32.add (local.get $end) (i32.const 1)))
        (br $scan)))
    (local.set $i (local.get $start))
    (block $none
      (loop $outer
        (br_if $none (i32.gt_s (i32.add (local.get $i) (i32.const 10)) (local.get $end)))
        (local.set $j (i32.const 0))
        (block $mismatch
          (loop $inner
            ;; lower case the letter: A-Z is 65-90, or 0x20 makes it a-z
            (local.set $c (i32.load8_u (i32.add (i32.add (local.get $ptr) (local.get $i)) (local.get $j))))
            (if (i32.and (i32.ge_u (local.get $c) (i32.const 65)) (i32.le_u (local.get $c) (i32.const 90)))
              (then (local.set $c (i32.or (local.get $c) (i32.const 32)))))
            (br_if $mismatch
              (i32.ne (local.get $c) (i32.load8_u (i32.add (i32.const 1075) (local.get $j)))))
            (local.set $j (i32.add (local.get $j) (i32.const 1)))
            (br_if $inner (i32.lt_u (local.get $j) (i32.const 10)))
            (return (i32.const 1))))
        (local.set $i (i32.add (local.get $i) (i32.const 1)))
        (br $outer)))
    (i32.const 0))

  (func (export "suggest_tags") (param $ptr i32) (param $len i32) (result i64)
    (local $at i32)
    (local $w i32)
    (local $h i32)
    (local $idx i32)

    ;; bit 0: screenshot
    (local.set $at (call $find (local.get $ptr) (local.get $len) (i32.const 1059) (i32.const 12)))
    (if (i32.ge_s (local.get $at) (i32.const 0))
      (then (local.set $idx
        (call $name_has_screenshot (local.get $ptr) (local.get $len) (local.get $at)))))

    ;; bit 1: panorama
    (local.set $at (call $find (local.get $ptr) (local.get $len) (i32.const 1024) (i32.const 13)))
    (if (i32.ge_s (local.get $at) (i32.const 0))
      (then (local.set $w (call $number (local.get $ptr) (local.get $len) (local.get $at)))))
    (local.set $at (call $find (local.get $ptr) (local.get $len) (i32.const 1041) (i32.const 14)))
    (if (i32.ge_s (local.get $at) (i32.const 0))
      (then (local.set $h (call $number (local.get $ptr) (local.get $len) (local.get $at)))))
    ;; w >= 2.5 * h, and both known
    (if (i32.and
          (i32.and (i32.gt_u (local.get $w) (i32.const 0)) (i32.gt_u (local.get $h) (i32.const 0)))
          (i32.ge_u (i32.mul (local.get $w) (i32.const 2)) (i32.mul (local.get $h) (i32.const 5))))
      (then (local.set $idx (i32.or (local.get $idx) (i32.const 2)))))

    (if (i32.eq (local.get $idx) (i32.const 0))
      (then (return (i64.or (i64.shl (i64.const 1089) (i64.const 32)) (i64.const 29)))))
    (if (i32.eq (local.get $idx) (i32.const 1))
      (then (return (i64.or (i64.shl (i64.const 1122) (i64.const 32)) (i64.const 41)))))
    (if (i32.eq (local.get $idx) (i32.const 2))
      (then (return (i64.or (i64.shl (i64.const 1167) (i64.const 32)) (i64.const 39)))))
    (if (i32.eq (local.get $idx) (i32.const 3))
      (then (return (i64.or (i64.shl (i64.const 1210) (i64.const 32)) (i64.const 52)))))
    unreachable)
)
