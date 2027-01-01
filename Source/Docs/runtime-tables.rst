###################
MOSA runtime tables
###################

This diagram represents the internal runtime tables within the MOSA virtual machine:

.. graphviz:: mosa-runtime-tables.dot

Table Definitions
-----------------

The assembly type count, method lookup counts, and protected region count each
occupy a native-pointer-sized slot. Their following pointer entries begin at the
next native-pointer-sized offset, including on 64-bit targets.

The object header's lock/status word is always 32 bits, immediately before the
native-sized type-definition pointer. Monitor operations must access only that
32-bit word while retaining the full native address; a 64-bit atomic operation
on x64 would also access the adjacent type-definition pointer.

.. csv-table::
   :header: "Internal String Object"
   :widths: 200

	Pointer to Method Table
	String Length
	Unicode String

.. csv-table::
   :header: "Assembly Table"
   :widths: 200

	Number of Assemblies
	Pointer to Assembly 1..N

.. csv-table::
   :header: "Assembly"
   :widths: 200

	Pointer to Assembly Name
	Pointer to Custom Attributes
	Flags: IsReflectionOnly
	Number of Types
	Pointer to Type Definition 1..N

.. csv-table::
   :header: "Type Definition"
   :widths: 200

	Pointer to Typeame
	Pointer to Custom Attributes
	Type Code & Attributes
	Type Size (array types: size of one element)
	Pointer to Assembly
	Pointer to Parent Type
	Pointer to Declaring Type
	Pointer to Element Type
	Pointer to Default Constructor Method
	Pointer to Properties Table
	Pointer to Fields Table
	Pointer to Interface Slot Table
	Pointer to Interface Bitmap
	Pointer to Variant Type Table
	Number of Methods
	Pointer to Method 1..N
	Pointer to Method Definition 1..N

.. csv-table::
   :header: "Variant Type Table"
   :widths: 200

	Number of Variant Types
	Pointer to Type Definition 1..N

The variant type table lists the closed types this type converts to through variance:
delegate variance (a closed delegate type converting to another closed delegate type of the
same open generic definition) and array covariance (a reference-type array converting to an
array of a base element type). It is null when the type has no variant types. Runtime class,
delegate and array type checks consult this table in addition to the parent type chain; see
``Internal.IsTypeCompatible``. Variant interfaces are not listed here — they are emitted into
the interface slot table and interface bitmap instead.

.. csv-table::
   :header: "Fields Table"
   :widths: 200

	Number of Fields
	Pointer to Field Definition 1..N

.. csv-table::
   :header: "Field Definition"
   :widths: 200

	Pointer to Fieldame
	Pointer to Custom Attributes
	Field Attributes
	Pointer to Field Type
	Address
	Offset / Size

.. csv-table::
   :header: "Properties Table"
   :widths: 200

	Number of Properties
	Pointer to Property Definition 1..N

.. csv-table::
   :header: "Property Definition"
   :widths: 200

	Pointer to Propertyame
	Pointer to Custom Attributes
	Property Attributes
	Pointer to Property Type
	Pointer to Getter Method Definition
	Pointer to Setter Method Defiinition

.. csv-table::
   :header: "Method Lookup Table"
   :widths: 200

	Number of Methods
	Pointer to Method (Starting Address)
	Method Size
	Pointer to Method Definition

.. csv-table::
   :header: "Protected Region Table"
   :widths: 200

	Number of Regions
	Number of IL Clauses
	Pointer to Protected Region Definition 1..N

.. csv-table::
   :header: "Protected Region Definition"
   :widths: 200

	Region Start
	Region End
	Region Handler
	Exception Handler Type
	Pointer to Exception Type (null for finally/fault and wildcard filters)
	Filter Offset (zero for non-filter clauses)
	Try Region Start
	Try Region End
	Clause Index in the IL exception table
	Parent Try Clause Index (uint.MaxValue when absent)
	Parent Funclet Clause Index (uint.MaxValue when absent)

Every field occupies one native-pointer-sized word. A logical IL clause can have
multiple region definitions when its protected address range is discontiguous;
those definitions share the same clause index. Field 11 was appended for funclet
ownership and is distinct from field 10's try-region parent. The funclet parent is
used when deciding whether a replacement-exception handler remains inside an
active cleanup.

.. csv-table::
   :header: "Exception Funclet Table"
   :widths: 200

	Table Size in Bytes
	Number of Funclet Clauses
	Funclet Clause 1..N
	. Clause Index
	. Number of Address Ranges
	. Address Range 1..N
	. . Start Offset (method-relative)
	. . End Offset (method-relative)

All entries occupy native-pointer-sized words. The method definition references
this table after its parameter-definition pointers. It describes native filter
ranges and allows dispatch to verify that an actual call site belongs to the
active filter clause.

.. csv-table::
   :header: "Interface Slot Table"
   :widths: 200

	Number of Interface Method Tables
	Pointer to Interface Method Table 1..N

.. csv-table::
   :header: "Interface Method Table"
   :widths: 200

	Pointer to Interface Type
	Number of Methods
	Pointer to Method Definition 1..N

.. csv-table::
   :header: "Method Definition"
   :widths: 200

	Pointer to Methodame
	Pointer to Custom Attributes
	Method Attributes
	Local & Parameter Stack Size
	Pointer to Method
	Pointer to Return Type Definition
	Pointer to Protected Region Table
	Pointer to Method GC Data
	Number of Parameters
	Exception Dispatch Context Slot Offset
	Exception Dispatch Object Slot Offset
	Pointer to Parameter Definition 1..N
	Pointer to Exception Funclet Table

The two dispatch slot offsets are signed native words containing frame-relative
offsets. They are zero when the method has no hidden dispatch slots. The exception
funclet table pointer follows all parameter-definition pointers, so its position
depends on the parameter count.

.. csv-table::
   :header: "Property Definition"
   :widths: 200

	Pointer to Parameterame
	Pointer to Custom Attributes
	Parameter Attributes
	Pointer to Parameter Type

.. csv-table::
   :header: "Custom Attributes Table"
   :widths: 200

	Number of Attributes
	Pointer to Custom Attribute 1..N

.. csv-table::
   :header: "Custom Attribute"
   :widths: 200

	Pointer to Attribute Type
	Pointer to Constructor Method
	Number of Arguments
	Pointer to Argument 1..N

.. csv-table::
   :header: "Custom Attribute Argument"
   :widths: 200

	Pointer to Argumentame
	Is Argument a Field
	Pointer to Argument Type
	Argument Size
	Argument

.. csv-table::
   :header: "Method GC Data"
   :widths: 200

	Pointer to SafePoint Table
	Pointer to Method GC Stack Data

.. csv-table::
   :header: "Method GC Stack Data"
   :widths: 200

	Number of Method GC Stack Entries
	Method GC Stack Entry 1..N (stored inline, in order)

.. csv-table::
   :header: "Method GC Stack Entry"
   :widths: 200

	Stack Offset (signed, relative to the stack frame register)
	Type (1=Object/0=Managed Pointer)
	Number of Live Ranges (currently always 1)
	Live Ranges 1..N
	. Address Offset (method-relative)
	. Address Range (length in bytes)

.. csv-table::
   :header: "Method SafePoint Table"
   :widths: 200

	Number of SafePoints
	SafePoint 1..N
	. Address Offset
	. Address Range
	. CPU Registers Bitmap (32 bit)
	. Type Bitmap (32 bit, 1=Object/0=Managed Pointer)
	. Breakpoint Indicator

.. csv-table::
   :header: "Static Root Table (<$>StaticRootTable)"
   :widths: 200

	Number of Roots
	Root 1..N
	. Address of the slot holding the reference (native pointer)
	. Type (1=Object/0=Managed Pointer, native word)

Reference-typed and managed-pointer static fields are stored in a pointer-sized ``$static$`` symbol; value-type statics are
stored in the field symbol and contribute one root per reference word. Fields that are never accessed are omitted.

.. csv-table::
   :header: "GC Poll Site Table (<$>GCPollSiteTable)"
   :widths: 200

	Number of poll sites (native word)
	Poll instruction addresses 1..N (native pointers)

