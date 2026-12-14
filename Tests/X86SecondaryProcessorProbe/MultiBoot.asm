BITS 16
ORG 0x7C00

	cli
	xor ax, ax
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov sp, 0x7C00
	mov [boot_drive], dl
	mov bx, 0x1000
	mov ax, 0x0202
	mov cx, 0x0002
	xor dh, dh
	int 0x13
	jc disk_error
	mov bx, 0x7000
	mov ax, 0x0201
	mov cx, 0x0004
	xor dh, dh
	mov dl, [boot_drive]
	int 0x13
	jc disk_error
	mov bx, 0x3000
	mov ax, 0x0201
	mov cx, 0x0005
	xor dh, dh
	mov dl, [boot_drive]
	int 0x13
	jc disk_error
	cli
	lgdt [gdt_descriptor]
	mov eax, cr0
	or eax, 1
	mov cr0, eax
	jmp 0x08:0x1000

disk_error:
	mov al, 'D'
	out 0xE9, al
.halt:
	cli
	hlt
	jmp .halt

align 8
gdt:
	dq 0
	dq 0x00CF9A000000FFFF
	dq 0x00CF92000000FFFF
gdt_descriptor:
	dw 23
	dd gdt
boot_drive: db 0

times 510 - ($ - $$) db 0
dw 0xAA55
