; Minimal PAL OCS A500 reset ROM. Assemble with vasm -m68000 -no-opt -Fbin.
        org     $f80000

CUSTOM  equ     $dff000
TABLE   equ     $020000
KERNEL  equ     $061470
TRIALS  equ     128

        dc.l    $07f000,reset

reset:
        lea     CUSTOM,a6
        move.w  #$7fff,$096(a6)
        move.w  #$7fff,$09a(a6)
        move.w  #$7fff,$09c(a6)
        move.b  #1,$bfe201           ; PA0 output, PA6 input
        clr.b   $bfe001              ; switch the Chip RAM overlay off

        lea     kernel_image(pc),a0
        lea     KERNEL,a1
        moveq   #(kernel_end-kernel_image)/2-1,d0
.copy:  move.w  (a0)+,(a1)+
        dbra    d0,.copy

        lea     TABLE,a5
        clr.l   (a5)
        clr.w   4(a5)
        move.w  #TRIALS,6(a5)
        addq.l  #8,a5
        moveq   #0,d7

        move.w  #$2c81,$08e(a6)
        move.w  #$28c0,$090(a6)
        move.w  #$0020,$092(a6)
        move.w  #$00c0,$094(a6)
        clr.w   $102(a6)
        clr.w   $108(a6)
        clr.w   $10a(a6)
        move.w  #$2200,$100(a6)
        move.w  #$ffff,$044(a6)
        move.w  #$ffff,$046(a6)
        clr.w   $064(a6)
        clr.w   $066(a6)
        move.w  #$8340,$096(a6)       ; two bitplanes, blitter, master. BLTPRI clear.

next_trial:
        move.w  6(a6),d0
        andi.w  #$ff00,d0
        cmpi.w  #$4000,d0
        bne.s   next_trial
        move.l  #$050000,$0e0(a6)
        move.l  #$054000,$0e4(a6)
        move.l  #$06050c,$050(a6)
        move.l  #$0509de,$054(a6)
        move.w  #$0900,$040(a6)
        clr.w   $042(a6)

calibration:
        move.b  $bfe001,d3           ; reference CIA strobe for the E phase
        move.w  6(a6),d4             ; reference beam sample, stored after the test
        move.w  d7,d0
        lsr.w   #2,d0
        andi.w  #30,d0
        lea     .padding(pc),a0
        jmp     0(a0,d0.w)
.padding:
        rept    15
        nop
        endr
        move.w  d7,d1
        andi.w  #7,d1
        addi.w  #$4222,d1
.align: move.w  6(a6),d5
        cmp.w   d1,d5
        bcs.s   .align
        jmp     KERNEL+$44           ; $0614b4

record:
        move.w  d7,(a5)+
        move.w  d1,(a5)+
        move.w  d4,(a5)+
        move.w  d5,(a5)+
        move.w  d6,(a5)+
        move.w  d2,(a5)+
        addq.w  #1,d7
        move.w  d7,TABLE+4
        cmpi.w  #TRIALS,d7
        bne.w   next_trial
        move.w  #$7fff,$096(a6)
        move.w  #$00f0,$180(a6)       ; green screen after the last sample
        move.l  #$43494135,TABLE     ; CIA5, written after the final row
.done:  bra.s   .done

kernel_image:
        move.w  6(a6),d6             ; $061470, guest-visible marker after BTST
        moveq   #0,d2                ; released mouse
        jmp     record
        dcb.b   $44-(*-kernel_image),0
        move.w  #$2017,$dff058       ; $0614b4, start the A+D minterm-$00 clear
        btst.b  #6,$bfe001           ; $0614bc, same opcode/extensions as Jim Power
        beq.s   .pressed             ; $0614c4, final fetch before the CIA read
        dc.w    $60a8                ; $0614c6, original branch to $061470
.pressed:
        move.w  6(a6),d6
        moveq   #1,d2
        jmp     record
kernel_end:
        dcb.b   $80000-(*-reset+8),0
