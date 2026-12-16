BITS 32
ORG 0x3000

	jmp setup
	times 0x10 - ($ - $$) db 0
	jmp check
	times 0x20 - ($ - $$) db 0
	jmp snapshot
	times 0x30 - ($ - $$) db 0
	jmp check_snapshot
	times 0x40 - ($ - $$) db 0
	jmp mask_timer

setup:
	pushad
	mov eax, [ebp + 0xF0]
	mov [saved_svr], eax
	mov eax, [ebp + 0x350]
	mov [saved_lint0], eax
	mov eax, [ebp + 0x360]
	mov [saved_lint1], eax
	mov edi, 0x30000
	xor eax, eax
	mov ecx, 512
	rep stosd
	mov eax, timer_irq
	mov [0x30100], ax
	mov word [0x30102], 8
	mov byte [0x30104], 0
	mov byte [0x30105], 0x8E
	shr eax, 16
	mov [0x30106], ax
	lidt [idt_descriptor]
	mov al, 0x11
	out 0x20, al
	out 0xA0, al
	mov al, 0x20
	out 0x21, al
	mov al, 0x28
	out 0xA1, al
	mov al, 4
	out 0x21, al
	mov al, 2
	out 0xA1, al
	mov al, 1
	out 0x21, al
	out 0xA1, al
	mov al, 0xFF
	out 0xA1, al
%ifdef MASK_TIMER
	out 0x21, al
%else
	mov al, 0xFE
	out 0x21, al
%endif
	mov al, 0x36
	out 0x43, al
	mov ax, 1193
	out 0x40, al
	mov al, ah
	out 0x40, al
	mov dword [ticks], 0
	sti
	popad
	jmp check

mask_timer:
	push eax
	mov al, 0xFF
	out 0x21, al
	pop eax
	ret

snapshot:
	push eax
	mov eax, [ticks]
	mov [previous_ticks], eax
	pop eax
	ret

check_snapshot:
	pushad
	mov eax, [previous_ticks]
	cmp eax, [ticks]
	je .failed
	jmp check_registers
.failed:
	popad
	stc
	ret

check:
	pushad
	mov eax, [ticks]
	mov ecx, 100000000
.wait:
	cmp eax, [ticks]
	jne check_registers
	pause
	loop .wait
	popad
	stc
	ret

check_registers:
	mov eax, [saved_svr]
	cmp eax, [ebp + 0xF0]
	jne .failed
	mov eax, [saved_lint0]
	cmp eax, [ebp + 0x350]
	jne .failed
	mov eax, [saved_lint1]
	cmp eax, [ebp + 0x360]
	jne .failed
	popad
	clc
	ret
.failed:
	popad
	stc
	ret

timer_irq:
	push eax
	inc dword [ticks]
	mov al, 0x20
	out 0x20, al
	pop eax
	iretd

idt_descriptor:
	dw 2047
	dd 0x30000
saved_svr: dd 0
saved_lint0: dd 0
saved_lint1: dd 0
ticks: dd 0
previous_ticks: dd 0

times 512 - ($ - $$) db 0
