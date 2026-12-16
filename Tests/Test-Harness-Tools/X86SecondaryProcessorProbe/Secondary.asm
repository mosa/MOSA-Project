BITS 16
ORG 0x7000

	cli
	cld
	xor ax, ax
	mov ds, ax
	lgdt [gdt_descriptor]
	mov eax, cr0
	or eax, 1
	mov cr0, eax
	jmp 0x08:protected_entry

BITS 32
protected_entry:
	mov ax, 0x10
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov esp, 0x6800
	mov eax, 1
	cpuid
	shr ebx, 24
	cmp ebx, 1
	jne fail
	mov dword [0x500], 1
park:
	cli
	hlt
	jmp park
fail:
	mov dword [0x500], -1
	jmp park

align 8
gdt:
	dq 0
	dq 0x00CF9A000000FFFF
	dq 0x00CF92000000FFFF
gdt_descriptor:
	dw 23
	dd gdt

times 512 - ($ - $$) db 0
