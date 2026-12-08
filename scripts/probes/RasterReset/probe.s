; PAL 8371 reset probe. Assemble with vasm -m68000 -no-opt -Fbin.
        org     $fc0000

        dc.l    $07f000,reset

reset:
        move.w  $dff006.l,d0        ; First instruction. Preserve this sample in D0.
        move.w  $dff004.l,d1        ; Agnus ID and high vertical bit.
        lea     $dff006.l,a0
        moveq   #127,d2
.sample:
        move.w  (a0),d3             ; Label successive refresh bursts on the bus.
        dbra    d2,.sample
        stop    #$2700              ; No custom, CIA or RAM writes throughout.

        dcb.b   $40000-(*-reset+8),0
