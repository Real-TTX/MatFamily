using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MatFamily.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "matfamily");

            migrationBuilder.CreateTable(
                name: "Circle",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Circle", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Setting",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    VapidPublicKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    VapidPrivateKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Setting", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CalendarEvent",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    Rule = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsPrivate = table.Column<bool>(type: "boolean", nullable: false),
                    ReminderMinutes = table.Column<int>(type: "integer", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalendarEvent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CalendarEvent_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FamilyList",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FamilyList", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FamilyList_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Person",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    CurrentCircleId = table.Column<long>(type: "bigint", nullable: true),
                    DigestTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    LastDigestDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NotifyReminders = table.Column<bool>(type: "boolean", nullable: false),
                    NotifyBoard = table.Column<bool>(type: "boolean", nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Person", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Person_Circle_CurrentCircleId",
                        column: x => x.CurrentCircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "EventChange",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    MovedToId = table.Column<long>(type: "bigint", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventChange", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventChange_CalendarEvent_EventId",
                        column: x => x.EventId,
                        principalSchema: "matfamily",
                        principalTable: "CalendarEvent",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventChange_CalendarEvent_MovedToId",
                        column: x => x.MovedToId,
                        principalSchema: "matfamily",
                        principalTable: "CalendarEvent",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Member",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PersonId = table.Column<long>(type: "bigint", nullable: true),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    Birthday = table.Column<DateOnly>(type: "date", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    FeedToken = table.Column<Guid>(type: "uuid", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Member", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Member_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Member_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "matfamily",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PushDevice",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Auth = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    LastSentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushDevice", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PushDevice_Person_UserId",
                        column: x => x.UserId,
                        principalSchema: "matfamily",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SentReminder",
                schema: "matfamily",
                columns: table => new
                {
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    PersonId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    SentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SentReminder", x => new { x.EventId, x.PersonId, x.Date });
                    table.ForeignKey(
                        name: "FK_SentReminder_CalendarEvent_EventId",
                        column: x => x.EventId,
                        principalSchema: "matfamily",
                        principalTable: "CalendarEvent",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SentReminder_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "matfamily",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EventMember",
                schema: "matfamily",
                columns: table => new
                {
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    MemberId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventMember", x => new { x.EventId, x.MemberId });
                    table.ForeignKey(
                        name: "FK_EventMember_CalendarEvent_EventId",
                        column: x => x.EventId,
                        principalSchema: "matfamily",
                        principalTable: "CalendarEvent",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventMember_Member_MemberId",
                        column: x => x.MemberId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Invite",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Token = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    MemberId = table.Column<long>(type: "bigint", nullable: true),
                    ExpiresDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UsedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invite", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Invite_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Invite_Member_MemberId",
                        column: x => x.MemberId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ListItem",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ListId = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Quantity = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Aisle = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AssigneeId = table.Column<long>(type: "bigint", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DueTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Rule = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RuleStart = table.Column<DateOnly>(type: "date", nullable: true),
                    IsDone = table.Column<bool>(type: "boolean", nullable: false),
                    DoneDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoneById = table.Column<long>(type: "bigint", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    RemindedFor = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ListItem_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ListItem_FamilyList_ListId",
                        column: x => x.ListId,
                        principalSchema: "matfamily",
                        principalTable: "FamilyList",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ListItem_Member_AssigneeId",
                        column: x => x.AssigneeId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ListItem_Member_DoneById",
                        column: x => x.DoneById,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Post",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AuthorId = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Post", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Post_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Post_Member_AuthorId",
                        column: x => x.AuthorId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Photo",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PostId = table.Column<long>(type: "bigint", nullable: true),
                    ContentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Photo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Photo_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Photo_Post_PostId",
                        column: x => x.PostId,
                        principalSchema: "matfamily",
                        principalTable: "Post",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PostComment",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PostId = table.Column<long>(type: "bigint", nullable: false),
                    AuthorId = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PostComment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PostComment_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PostComment_Member_AuthorId",
                        column: x => x.AuthorId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PostComment_Post_PostId",
                        column: x => x.PostId,
                        principalSchema: "matfamily",
                        principalTable: "Post",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PostLike",
                schema: "matfamily",
                columns: table => new
                {
                    PostId = table.Column<long>(type: "bigint", nullable: false),
                    MemberId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PostLike", x => new { x.PostId, x.MemberId });
                    table.ForeignKey(
                        name: "FK_PostLike_Member_MemberId",
                        column: x => x.MemberId,
                        principalSchema: "matfamily",
                        principalTable: "Member",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PostLike_Post_PostId",
                        column: x => x.PostId,
                        principalSchema: "matfamily",
                        principalTable: "Post",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PhotoContent",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoContent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhotoContent_Photo_Id",
                        column: x => x.Id,
                        principalSchema: "matfamily",
                        principalTable: "Photo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Recipe",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ingredients = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    Steps = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    Servings = table.Column<int>(type: "integer", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: true),
                    SourceUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsFavorite = table.Column<bool>(type: "boolean", nullable: false),
                    PhotoId = table.Column<long>(type: "bigint", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Recipe_Photo_PhotoId",
                        column: x => x.PhotoId,
                        principalSchema: "matfamily",
                        principalTable: "Photo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Meal",
                schema: "matfamily",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecipeId = table.Column<long>(type: "bigint", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdateUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdateState = table.Column<short>(type: "smallint", nullable: false),
                    CircleId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meal", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Meal_Circle_CircleId",
                        column: x => x.CircleId,
                        principalSchema: "matfamily",
                        principalTable: "Circle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Meal_Recipe_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "matfamily",
                        principalTable: "Recipe",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvent_CircleId",
                schema: "matfamily",
                table: "CalendarEvent",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvent_CircleId_StartDate",
                schema: "matfamily",
                table: "CalendarEvent",
                columns: new[] { "CircleId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EventChange_EventId_Date",
                schema: "matfamily",
                table: "EventChange",
                columns: new[] { "EventId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventChange_MovedToId",
                schema: "matfamily",
                table: "EventChange",
                column: "MovedToId");

            migrationBuilder.CreateIndex(
                name: "IX_EventMember_MemberId",
                schema: "matfamily",
                table: "EventMember",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_FamilyList_CircleId",
                schema: "matfamily",
                table: "FamilyList",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Invite_CircleId",
                schema: "matfamily",
                table: "Invite",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Invite_MemberId",
                schema: "matfamily",
                table: "Invite",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_Invite_Token",
                schema: "matfamily",
                table: "Invite",
                column: "Token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ListItem_AssigneeId",
                schema: "matfamily",
                table: "ListItem",
                column: "AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_ListItem_CircleId",
                schema: "matfamily",
                table: "ListItem",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_ListItem_CircleId_DueDate",
                schema: "matfamily",
                table: "ListItem",
                columns: new[] { "CircleId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ListItem_DoneById",
                schema: "matfamily",
                table: "ListItem",
                column: "DoneById");

            migrationBuilder.CreateIndex(
                name: "IX_ListItem_ListId",
                schema: "matfamily",
                table: "ListItem",
                column: "ListId");

            migrationBuilder.CreateIndex(
                name: "IX_Meal_CircleId",
                schema: "matfamily",
                table: "Meal",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Meal_CircleId_Date",
                schema: "matfamily",
                table: "Meal",
                columns: new[] { "CircleId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Meal_RecipeId",
                schema: "matfamily",
                table: "Meal",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_Member_CircleId",
                schema: "matfamily",
                table: "Member",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Member_CircleId_PersonId",
                schema: "matfamily",
                table: "Member",
                columns: new[] { "CircleId", "PersonId" },
                unique: true,
                filter: "\"PersonId\" IS NOT NULL AND \"UpdateState\" <> 0");

            migrationBuilder.CreateIndex(
                name: "IX_Member_FeedToken",
                schema: "matfamily",
                table: "Member",
                column: "FeedToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Member_PersonId",
                schema: "matfamily",
                table: "Member",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Person_CurrentCircleId",
                schema: "matfamily",
                table: "Person",
                column: "CurrentCircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Photo_CircleId",
                schema: "matfamily",
                table: "Photo",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Photo_PostId",
                schema: "matfamily",
                table: "Photo",
                column: "PostId");

            migrationBuilder.CreateIndex(
                name: "IX_Post_AuthorId",
                schema: "matfamily",
                table: "Post",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_Post_CircleId",
                schema: "matfamily",
                table: "Post",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Post_CircleId_CreateDate",
                schema: "matfamily",
                table: "Post",
                columns: new[] { "CircleId", "CreateDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PostComment_AuthorId",
                schema: "matfamily",
                table: "PostComment",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_PostComment_CircleId",
                schema: "matfamily",
                table: "PostComment",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_PostComment_PostId",
                schema: "matfamily",
                table: "PostComment",
                column: "PostId");

            migrationBuilder.CreateIndex(
                name: "IX_PostLike_MemberId",
                schema: "matfamily",
                table: "PostLike",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_PushDevice_Endpoint",
                schema: "matfamily",
                table: "PushDevice",
                column: "Endpoint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PushDevice_UserId",
                schema: "matfamily",
                table: "PushDevice",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Recipe_CircleId",
                schema: "matfamily",
                table: "Recipe",
                column: "CircleId");

            migrationBuilder.CreateIndex(
                name: "IX_Recipe_PhotoId",
                schema: "matfamily",
                table: "Recipe",
                column: "PhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_SentReminder_PersonId",
                schema: "matfamily",
                table: "SentReminder",
                column: "PersonId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventChange",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "EventMember",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Invite",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "ListItem",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Meal",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "PhotoContent",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "PostComment",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "PostLike",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "PushDevice",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "SentReminder",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Setting",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "FamilyList",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Recipe",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "CalendarEvent",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Photo",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Post",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Member",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Person",
                schema: "matfamily");

            migrationBuilder.DropTable(
                name: "Circle",
                schema: "matfamily");
        }
    }
}
