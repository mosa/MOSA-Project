; Copyright (c) MOSA Project. Licensed under the New BSD License.
BITS 64
ORG 0

; Limine passes its CPU record in RDI. The handoff begins with an IDTR.
start:
	cli
	cld
	mov rsi, [rdi + 24]
	mov rsp, [rsi + 32]
	lidt [rsi]
	mov [rsi + 40], rsp
	mov eax, 1
	xor ecx, ecx
	cpuid
	shr ebx, 24
	cmp ebx, [rsi + 20]
	jne failed
	mov dword [rsi + 16], 1
	cmp qword [rsi + 48], 0
	je .no_managed_entry
	call qword [rsi + 48]
	mov rsi, rsp
	sub rsi, 1
	and rsi, -16384
	mov rsi, [rsi]
	mov dword [rsi + 16], 2
	jmp park
.no_managed_entry:
	cmp dword [rsi + 24], 0
	je park
.wait_test:
	pause
	cmp dword [rsi + 28], 0
	je .wait_test
	int3
park:
	hlt
	jmp park
failed:
	mov dword [rsi + 16], -1
	jmp park

times 128 - ($ - $$) db 0x90
exception:
	cli
	mov rax, rsp
	and rax, -16384
	mov rax, [rax]
	mov dword [rax + 16], -1
.exception_park:
	hlt
	jmp .exception_park

times 160 - ($ - $$) db 0x90
