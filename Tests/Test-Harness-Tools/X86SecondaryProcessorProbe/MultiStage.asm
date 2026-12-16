BITS 32
ORG 0x1000

%ifdef LATE_FIRST
%define DEFER_ACK
%endif

	mov ax, 0x10
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov esp, 0x6000
	cld

	mov eax, 1
	cpuid
	bt edx, 9
	jnc fail
	shr ebx, 24
	test ebx, ebx
	jnz fail
	mov ecx, 0x1B
	rdmsr
	test eax, 0x800
	jz fail
	test eax, 0x400
	jnz fail
	and eax, 0xFFFFF000
	cmp eax, 0xFEE00000
	jne fail
	test edx, edx
	jnz fail
	mov ebp, eax
	test dword [ebp + 0xF0], 0x100
	jz fail

	xor eax, eax
	mov edi, 0x20000
	mov ecx, 3072
	rep stosd
	mov dword [0x20000], 0x21003
	mov dword [0x20FEC], 0x22003
	mov dword [0x22800], 0xFEE0001B
	mov edi, 0x21000
	mov eax, 3
	mov ecx, 1024
.map:
	stosd
	add eax, 4096
	loop .map

	mov esi, 0x7000
	mov edi, 0x8000
	mov ecx, 128
	rep movsd
	mov esi, 0x7000
	mov edi, 0x9000
	mov ecx, 128
	rep movsd
%ifdef LATE_FIRST
	mov esi, 0x7000
	mov edi, 0xA000
	mov ecx, 128
	rep movsd
	mov dword [0x4FF0], 0
	mov dword [0x4FF4], 0
%endif

	mov ebx, 1
.prepare:
	mov eax, ebx
	dec eax
	shl eax, 6
	lea edi, [eax + 0x5000]
	mov dword [edi], 0x41504D32
	mov dword [edi + 4], 1
	mov [edi + 8], ebx
	mov dword [edi + 12], 0x20000
	mov eax, ebx
	dec eax
	shl eax, 12
	add eax, 0x10000
	mov [edi + 16], eax
	add eax, 0x1000
	mov [edi + 20], eax
	mov dword [edi + 24], 0
	mov dword [edi + 28], 0xFEE00000
	mov [edi + 32], ebx
	mov eax, ebx
	add eax, 6
	shl eax, 12
%ifdef LATE_FIRST
	cmp ebx, 1
	jne .patch
	mov eax, 0xA000
.patch:
%endif
	mov [edi + 36], eax
	mov [eax + 84], edi
	inc ebx
	cmp ebx, 4
	jne .prepare

%ifdef LATE_FIRST
	mov esi, late_gate
	mov edi, 0x7000
	mov ecx, late_gate_end - late_gate
	rep movsb
%endif
%ifdef PIC_TIMER
	call 0x3000
	jc irq_failed
%endif
	mov ebx, 1
.start:
%ifdef PIC_TIMER
%ifdef MASK_DURING_START
	call 0x3040
%endif
	call 0x3020
%endif
	call start_secondary
	jc fail
%ifdef PIC_TIMER
	call 0x3030
	jc irq_failed
%endif
%ifdef LATE_FIRST
	cmp ebx, 1
	jne .not_first
	mov ecx, 100000000
.wait_gate:
	cmp dword [0x4FF4], 1
	je .gate_ready
	pause
	loop .wait_gate
	jmp fail
.gate_ready:
	mov ecx, 10000
.wait_without_ack:
	cmp dword [0x5018], 0
	jne fail
	pause
	loop .wait_without_ack
.not_first:
	cmp ebx, 2
	jne .next
	call wait_secondary
	jc fail
	cmp dword [0x5018], 0
	jne fail
	mov dword [0x4FF0], 1
	mov ebx, 1
	call wait_secondary
	jc fail
	mov ebx, 2
.next:
%elifndef DEFER_ACK
	call wait_secondary
	jc start_failed
%endif
%ifdef PIC_TIMER
	call 0x3010
	jc irq_failed
%endif
	inc ebx
	cmp ebx, 4
	jne .start

%ifdef DEFER_ACK
	mov ebx, 1
.wait_all:
	call wait_secondary
	jc start_failed
	inc ebx
	cmp ebx, 4
	jne .wait_all
%endif

	cmp dword [0x5018], 4
	jne fail
	cmp dword [0x5058], 4
	jne fail
	cmp dword [0x5098], 4
	jne fail
%ifdef TEST_NMI
	mov dword [ebp + 0x310], 0x01000000
	mov dword [ebp + 0x300], 0x400
	call wait_icr
	jc fail
	mov ecx, 100000000
.wait_nmi:
	cmp dword [0x5018], -1
	je .nmi_received
	pause
	loop .wait_nmi
	jmp fail
.nmi_received:
	cmp dword [0x5058], 4
	jne fail
	cmp dword [0x5098], 4
	jne fail
%endif
%ifdef PIC_TIMER
	call 0x3010
	jc irq_failed
%endif
	mov esi, pass_message
	jmp print

start_failed:
%ifdef PIC_TIMER
	call 0x3010
	jc irq_failed
%endif
	cmp ebx, 3
	jne fail
	cmp dword [0x5018], 4
	jne fail
	cmp dword [0x5058], 4
	jne fail
	cmp dword [0x5098], 0
	jne fail
	mov esi, missing_message
	jmp print

start_secondary:
	mov eax, ebx
	shl eax, 24
	mov [ebp + 0x310], eax
	mov dword [ebp + 0x300], 0xC500
	call wait_icr
	jc .failed
	mov cx, 11932
	call pit_delay
	mov eax, ebx
	shl eax, 24
	mov [ebp + 0x310], eax
	mov dword [ebp + 0x300], 0x0500
	call wait_icr
	jc .failed
	mov cx, 11932
	call pit_delay
	mov eax, ebx
	shl eax, 24
	mov [ebp + 0x310], eax
	lea eax, [ebx + 0x606]
	mov [ebp + 0x300], eax
	call wait_icr
	jc .failed
	mov cx, 239
	call pit_delay
	mov eax, ebx
	shl eax, 24
	mov [ebp + 0x310], eax
	lea eax, [ebx + 0x606]
	mov [ebp + 0x300], eax
	call wait_icr
	ret
.failed:
	stc
	ret

wait_secondary:
	mov eax, ebx
	dec eax
	shl eax, 6
	lea edi, [eax + 0x5018]
	mov ecx, 100000000
.wait:
	cmp dword [edi], 4
	je .online
	cmp dword [edi], -1
	je .failed
	pause
	loop .wait
.failed:
	stc
	ret
.online:
	clc
	ret

wait_icr:
	mov ecx, 10000000
.loop:
	test dword [ebp + 0x300], 0x1000
	jz .done
	pause
	loop .loop
	stc
	ret
.done:
	clc
	ret

pit_delay:
	in al, 0x61
	mov ah, al
	and al, 0xFC
	out 0x61, al
	mov al, 0xB0
	out 0x43, al
	mov al, cl
	out 0x42, al
	mov al, ch
	out 0x42, al
	mov al, ah
	and al, 0xFC
	or al, 1
	out 0x61, al
.wait:
	in al, 0x61
	test al, 0x20
	jz .wait
	mov al, ah
	out 0x61, al
	ret

%ifdef PIC_TIMER
irq_failed:
	mov esi, irq_message
	jmp print
%endif
fail:
	mov esi, fail_message
print:
	lodsb
	test al, al
	jz halt
	out 0xE9, al
	jmp print
halt:
	cli
	hlt
	jmp halt

pass_message: db 'PASS', 0
fail_message: db 'FAIL', 0
missing_message: db 'MISSING', 0
%ifdef PIC_TIMER
irq_message: db 'IRQ', 0
%endif

%ifdef LATE_FIRST
BITS 16
late_gate:
	cli
	xor ax, ax
	mov ds, ax
	mov dword [0x4FF4], 1
.wait:
	cmp dword [0x4FF0], 1
	jne .wait
	jmp 0x0A00:0
late_gate_end:
BITS 32
%endif

times 1024 - ($ - $$) db 0
