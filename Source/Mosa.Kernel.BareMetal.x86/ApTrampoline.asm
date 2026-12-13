BITS 16
ORG 0

start:
	cli
	cld

	xor eax, eax
	mov ax, cs
	shl eax, 4
	mov ebx, eax
	mov [cs:far_jump], eax
	add dword [cs:far_jump], protected_entry
	mov word [cs:far_jump + 4], 0x08

	mov eax, ebx
	add eax, gdt
	mov [cs:gdt_descriptor + 2], eax
	o32 lgdt [cs:gdt_descriptor]

	mov eax, cr0
	or eax, 1
	mov cr0, eax
	o32 jmp far [cs:far_jump]

BITS 32
protected_entry:
	mov ax, 0x10
	mov ds, ax
	mov es, ax
	mov ss, ax

	mov esi, 0xABCD1234
	cmp dword [esi], 0x41504D32
	jne ap_failed
	cmp dword [esi + 4], 1
	jne ap_failed

	mov eax, [esi + 12]
	test eax, eax
	jz ap_failed
	test eax, 0xFFF
	jnz ap_failed
	mov edx, [esi + 16]
	test edx, edx
	jz ap_failed
	cmp dword [esi + 20], edx
	jbe ap_failed
	mov cr3, eax

	mov eax, cr0
	or eax, 0x80000000
	mov cr0, eax

	mov eax, [esi + 28]
	cmp eax, 0xF0000000
	jb ap_failed

	mov dword [esi + 24], 2
	mov eax, [esi + 8]
	cmp eax, [esi + 32]
	jne ap_failed

	mov dword [esi + 24], 3
	mov esp, [esi + 20]
	mov eax, [esi + 28]
	mov eax, [eax + 0x20]
	shr eax, 24
	cmp eax, [esi + 8]
	jne ap_failed

	mov dword [esi + 24], 4

ap_park:
	cli
	hlt
	jmp ap_park

ap_failed:
	mov dword [esi + 24], 0xFFFFFFFF
	cli
	hlt
	jmp ap_failed

align 8
gdt:
	dq 0
	dw 0xFFFF, 0x0000
	db 0x00, 0x9A, 0xCF, 0x00
	dw 0xFFFF, 0x0000
	db 0x00, 0x92, 0xCF, 0x00
gdt_end:

gdt_descriptor:
	dw gdt_end - gdt - 1
	dd 0

far_jump:
	dd 0
	dw 0

times 512 - ($ - $$) db 0
