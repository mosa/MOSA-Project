BITS 16
ORG 0

start:
	cli
	cld

	; Derive the physical base from the SIPI-style CS:IP entry state.
	xor eax, eax
	mov ax, cs
	shl eax, 4
	mov ebx, eax
	mov [cs:far_jump], eax
	add dword [cs:far_jump], protected_entry
	mov word [cs:far_jump + 4], 0x08

	; The descriptor base is relocated with the image; code/data segments stay flat.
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

	cmp dword [0x6000], 0x48544E44
	jne invalid_handoff
	cmp dword [0x6004], 1
	jne invalid_handoff
	cmp dword [0x6008], 32
	jne invalid_handoff
	cmp dword [0x600C], 0x2A
	jne invalid_handoff
	cmp dword [0x6010], 0x1000
	jne invalid_handoff
	test dword [0x6010], 0xFFF
	jnz invalid_handoff

	mov eax, [0x6014]
	mov edx, [0x6018]
	cmp eax, 0x3000
	jb invalid_handoff
	cmp edx, 0x400000
	ja invalid_handoff
	cmp eax, edx
	jae invalid_handoff
	test eax, 0xFFF
	jnz invalid_handoff
	test edx, 0xF
	jnz invalid_handoff

	; Reject overlap with the handoff [0x6000,0x6020) or relocated image.
	cmp edx, 0x6000
	jbe .handoff_clear
	cmp eax, 0x6020
	jb invalid_handoff
.handoff_clear:
	lea ecx, [ebx + 512]
	cmp edx, ebx
	jbe .image_clear
	cmp eax, ecx
	jb invalid_handoff
.image_clear:
	mov esp, edx
	mov eax, [0x6010]
	mov cr3, eax
	mov eax, cr0
	or eax, 0x80000000
	mov cr0, eax
	jmp short .paging_enabled
.paging_enabled:
	mov eax, cr0
	test eax, 0x80000000
	jz invalid_handoff
	mov eax, 0x50414745
	push eax
	pop eax
	cmp eax, 0x50414745
	jne invalid_handoff
	mov dword [0x601C], 0x50524F54

	mov dx, 0xE9
	mov al, 'P'
	out dx, al
	mov al, 'A'
	out dx, al
	mov al, 'S'
	out dx, al
	mov al, 'S'
	out dx, al
.halt:
	hlt
	jmp .halt

invalid_handoff:
	mov dword [0x601C], 0x4641494C
	mov dx, 0xE9
	mov al, 'F'
	out dx, al
	mov al, 'A'
	out dx, al
	mov al, 'I'
	out dx, al
	mov al, 'L'
	out dx, al
.halt_error:
	hlt
	jmp .halt_error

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
