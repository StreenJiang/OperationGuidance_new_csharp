using System.Data;
using Dapper;
using OperationGuidance_service.Attributes;
using OperationGuidance_service.Constants;
using OperationGuidance_service.Services;
using OperationGuidance_service.Database;
using OperationGuidance_service.Models;
using OperationGuidance_service.Models.DTOs;
using OperationGuidance_service.Models.Requests;
using OperationGuidance_service.Models.Responses;
using OperationGuidance_service.Utils;
using System.Data.Common;
using log4net;
using OperationGuidance_service.Services.AbstractClasses;
using OperationGuidance_service.Models.AbstractClasses;
using OperationGuidance_service.Wrapper.AbstractClasses;
using Newtonsoft.Json;
using OperationGuidance_service.Configurations;
using System.Text.RegularExpressions;

namespace OperationGuidance_service.Controllers {
    [Api]
    public sealed class OperationGuidanceApis {
        private ILog logger = SystemUtils.GetLogger(typeof(OperationGuidanceApis));

        [Autowired]
        private UserAccountInfoService _userAccountInfoService;
        [Autowired]
        private ProductMissionService _productMissionService;
        [Autowired]
        private ProductSideService _productSideService;
        [Autowired]
        private ProductBoltService _productBoltService;
        [Autowired]
        private DeviceArmService _deviceArmService;
        [Autowired]
        private DeviceToolService _deviceToolService;
        [Autowired]
        private DeviceSerialPortService _deviceSerialPortService;
        [Autowired]
        private DeviceCommunicationService _deviceCommunicationService;
        [Autowired]
        private DeviceIoService _deviceIoService;
        [Autowired]
        private WorkstationService _workstationService;
        [Autowired]
        private OperationDataService _operationDataService;
        [Autowired]
        private BarCodeMatchingRuleService _barCodeMatchingRuleService;
        [Autowired]
        private MissionRecordService _missionRecordService;
        [Autowired]
        private MacAddressesService _macAddressesService;
        [Autowired]
        private CurveDataService _curveDataService;
        [Autowired]
        private OuterDatabaseConfigGlbService _outerDatabaseConfigGlbService;
        [Autowired]
        private DapperDBService _dapperDBService;
        [Autowired]
        private ScrewBitCounterService _screwBitCounterService;
        [Autowired]
        private MatCodeMapWhycService _matCodeMapWhycService;
        [Autowired]
        private PartsBarCodeService _partsBarCodeService;
        [Autowired]
        private SqlExecuteRecordService _sqlExecuteRecordService;

        #region 用户账户信息相关
        // 根据用户ID查询用户信息
        public FindUserByIdRsp FindUserById(FindUserByIdReq req) {
            FindUserByIdRsp rsp = new();
            UserAccountInfo? userAccountInfo = _userAccountInfoService.FindById(req.UserId);
            if (userAccountInfo != null) {
                CommonUtils.ObjectConverter<UserAccountInfo, UserAccountInfoDTO>(userAccountInfo, rsp.UserAccountInfoDTO);
            }
            return rsp;
        }
        // 查询用户列表
        public QueryUserAccountInfoListRsp QueryUserAccountInfoList(QueryUserAccountInfoListReq req) {
            List<UserAccountInfo> userAccountInfos;
            if (SystemUtils.IsAdmin) {
                userAccountInfos = _userAccountInfoService.QueryListWithoutUserId();
            } else {
                userAccountInfos = _userAccountInfoService.QueryList(req.UserId);
            }
            userAccountInfos = userAccountInfos.Where(u => u.user_id != -1).ToList();
            List<UserAccountInfoDTO> userAccountInfoDTOs = new();
            CommonUtils.ObjectConverter<UserAccountInfo, UserAccountInfoDTO>(userAccountInfos, userAccountInfoDTOs);
            return new() {
                UserAccountInfoDTOs = userAccountInfoDTOs,
            };
        }
        // 新增用户
        public AddOrUpdateUserAccountInfoRsp AddOrUpdateUserAccountInfo(AddOrUpdateUserAccountInfoReq req) {
            UserAccountInfoDTO userAccountInfoDTO = req.UserAccountInfoDTO;
            UserAccountInfo userAccountInfo = new();
            CommonUtils.ObjectConverter<UserAccountInfoDTO, UserAccountInfo>(userAccountInfoDTO, userAccountInfo);

            string? password = userAccountInfo.password;
            string? operation_password = userAccountInfo.operation_password;
            if (password != null && !SystemUtils.IsMD5(password)) {
                userAccountInfo.password = SystemUtils.ToMD5String(password);
            }
            if (operation_password != null && !SystemUtils.IsMD5(operation_password)) {
                userAccountInfo.operation_password = SystemUtils.ToMD5String(operation_password);
            }

            UserAccountInfo? userAccountInfoNew = _userAccountInfoService.InsertOrUpdate(userAccountInfo);
            if (userAccountInfoNew != null) {
                userAccountInfoDTO.id = userAccountInfoNew.id;
            }

            return new() {
                UserAccountInfoDTO = userAccountInfoDTO,
            };
        }
        // 删除用户
        public DeleteUserAccountInfoByIdsRsp DeleteUserAccountInfo(DeleteUserAccountInfoByIdsReq req) {
            int deletedRows = _userAccountInfoService.DeleteByIds(req.Ids);

            DeleteUserAccountInfoByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        // 根据条件查找用户信息，用于新增、编辑的判断
        public FindUserByConditionForCheckingRsp FindUserByConditionForChecking(FindUserByConditionForCheckingReq req) {
            UserAccountInfoDTO? userAccountInfoDTO = null;
            string sql = $"select * from {_userAccountInfoService.TableName} where {_userAccountInfoService.ConditionWithoutUserId}";
            Dictionary<string, object> parameters = new();

            int id = req.Id;
            int? staff_id = req.StaffId;
            string? account = req.Account;
            if (staff_id != null || !string.IsNullOrEmpty(account)) {
                string condition = "";
                if (staff_id != null) {
                    condition += "staff_id = @staff_id";
                    parameters.Add("staff_id", staff_id);
                }
                if (!string.IsNullOrEmpty(account)) {
                    if (!string.IsNullOrEmpty(condition)) {
                        condition += " or ";
                    }
                    condition += "account = @account";
                    parameters.Add("account", account);
                }
                if (!string.IsNullOrEmpty(condition)) {
                    sql += $" and ({condition})";
                }
                if (id > 0) {
                    sql += " and id <> @id";
                    parameters.Add("id", id);
                }
                List<UserAccountInfo> userAccountInfos = _userAccountInfoService.FindBySql(sql, parameters);
                if (userAccountInfos.Count > 0) {
                    userAccountInfoDTO = new();
                    CommonUtils.ObjectConverter<UserAccountInfo, UserAccountInfoDTO>(userAccountInfos[0], userAccountInfoDTO);
                }
            }
            return new() {
                UserAccountInfoDTO = userAccountInfoDTO,
            };
        }
        // 登录验证
        public LoginValidateRsp LoginValidate(LoginValidateReq req) {
            bool succeed = true;
            string failedReason = string.Empty;
            UserAccountInfoDTO? userDTO = null;
            string sql = $"select * from {_userAccountInfoService.TableName} where {_userAccountInfoService.ConditionWithoutUserId}";
            List<UserAccountInfo> users = _userAccountInfoService.FindBySql($"{sql} and account = @account", new() { { "@account", req.Account } });
            if (users.Count <= 0) {
                succeed = false;
                failedReason = "账户名不存在";
            } else {
                UserAccountInfo? user = users.SingleOrDefault(u => u.account == req.Account);
                if (user == null) {
                    succeed = false;
                    failedReason = "账户名不存在";
                } else {
                    userDTO = new();
                    CommonUtils.ObjectConverter<UserAccountInfo, UserAccountInfoDTO>(user, userDTO);

                    string? password = req.Password;
                    if (user.password != null && password != null) {
                        string md5_password = SystemUtils.ToMD5String(password);
                        if (user.password != md5_password && user.password.ToLower() != md5_password.ToLower() && user.password != password) {
                            succeed = false;
                            failedReason = "密码错误";
                        }
                    } else if (string.IsNullOrEmpty(user.password) && !string.IsNullOrEmpty(password)
                        || !string.IsNullOrEmpty(user.password) && string.IsNullOrEmpty(password)) {
                        succeed = false;
                        failedReason = "密码错误";
                    }
                }
            }
            return new() {
                Succeed = succeed,
                FailedReason = failedReason,
                UserAccountInfoDTO = userDTO,
            };
        }
        // 管理员密码验证
        public AdminPasswordValidateRsp AdminPasswordValidate(AdminPasswordValidateReq req) {
            bool succeed = true;
            string sql = $"select * from {_userAccountInfoService.TableName} where {_userAccountInfoService.ConditionWithoutUserId}";
            List<UserAccountInfo> users = _userAccountInfoService.FindBySql($"{sql} and operation_password = @operation_password",
                    new() { { "@operation_password", SystemUtils.ToMD5String(req.AdminPassword) } });
            if (users.Count <= 0) {
                succeed = false;
            }
            return new() {
                Succeed = succeed,
            };
        }
        // 修改admin密码
        public string ChangeAdminPassword(ChangeAdminPasswordReq req) {
            if (!SystemUtils.IsAdmin) {
                return "权限不足";
            }

            string sql = $"select * from {_userAccountInfoService.TableName} where {_userAccountInfoService.ConditionWithoutUserId} and account = 'admin'";
            List<UserAccountInfo> users = _userAccountInfoService.FindBySql(sql);

            if (users.Count == 0) {
                return "未找到admin账户";
            }

            UserAccountInfo admin = users[0];

            if (!string.IsNullOrEmpty(req.Password)) {
                admin.password = SystemUtils.ToMD5String(req.Password);
            }
            if (!string.IsNullOrEmpty(req.OperationPassword)) {
                admin.operation_password = SystemUtils.ToMD5String(req.OperationPassword);
            }

            _userAccountInfoService.UpdateEntity(admin);
            return "";
        }
        // 重新导入物料码
        public ReimportPartsBarcodeRsp ReimportPartsBarcode(ReimportPartsBarcodeReq req) {
            ReimportPartsBarcodeRsp rsp = new();

            if (!SystemUtils.IsAdmin) {
                rsp.ErrorMessage = "权限不足";
                return rsp;
            }

            using DbConnection conn = DbConnector.GetConnection();
            DbTransaction transaction = conn.BeginTransaction();
            _partsBarCodeService.UseConnection(conn, transaction);
            _missionRecordService.UseConnection(conn, transaction);
            _sqlExecuteRecordService.UseConnection(conn, transaction);
            try {
                // 0. count total rows to delete for progress estimation
                string deleteCountSql = $"select count(*) from parts_bar_code where deleted = {(int)YesOrNo.NO}";
                int totalToDelete = _partsBarCodeService.ExecuteScalar(deleteCountSql);

                // 1. batch delete all rows in parts_bar_code (avoids 10s command timeout on large tables)
                const int deleteBatchSize = 1000;
                int deletedTotal = 0;
                while (true) {
                    string deleteSql = SystemUtils.GetDBTypes() switch {
                        DBTypes.SQLSERVER => $"delete top({deleteBatchSize}) from parts_bar_code where deleted = {(int)YesOrNo.NO}",
                        _ => $"delete from parts_bar_code where deleted = {(int)YesOrNo.NO} limit {deleteBatchSize}",
                    };
                    int affected = _partsBarCodeService.ExecuteSql(deleteSql);
                    if (affected == 0) break;
                    deletedTotal += affected;
                    req.OnProgress?.Invoke(new ReimportProgressInfo {
                        Phase = "deleting",
                        DeletedCount = deletedTotal,
                        TotalToDelete = totalToDelete,
                    });
                }
                rsp.DeletedRows = deletedTotal;

                // 2. keyset pagination through mission_record (ORDER BY id, avoids O(n^2) OFFSET scan)
                string baseSelectSql = $"select * from {_missionRecordService.TableName} where {_missionRecordService.ConditionWithoutUserId} and parts_bar_code is not null and parts_bar_code != ''";
                const int batchSize = 1000;
                int lastId = 0;
                int totalInserted = 0;
                // 0. count total mission_record rows for progress estimation
                string countSql = $"select count(*) from {_missionRecordService.TableName} where {_missionRecordService.ConditionWithoutUserId} and parts_bar_code is not null and parts_bar_code != ''";
                int totalRows = _missionRecordService.ExecuteScalar(countSql);
                int totalBatches = (int)Math.Ceiling((double)totalRows / batchSize);
                int batchCount = 0;

                while (true) {
                    string whereClause = lastId > 0 ? $" and id > {lastId}" : "";
                    string selectSql = SystemUtils.GetDBTypes() switch {
                        DBTypes.SQLSERVER => $"{baseSelectSql}{whereClause} ORDER BY id OFFSET 0 ROWS FETCH NEXT {batchSize} ROWS ONLY",
                        _ => $"{baseSelectSql}{whereClause} ORDER BY id LIMIT {batchSize}",
                    };
                    List<MissionRecord> records = _missionRecordService.FindBySql(selectSql);
                    if (records.Count == 0) break;

                    // 3. split comma-separated barcodes
                    List<PartsBarCode> entities = new();
                    foreach (MissionRecord record in records) {
                        if (string.IsNullOrEmpty(record.parts_bar_code)) continue;

                        string[] barcodes = record.parts_bar_code.Split(',');
                        foreach (string barcode in barcodes) {
                            string trimmed = barcode.Trim();
                            if (string.IsNullOrEmpty(trimmed)) continue;

                            entities.Add(new PartsBarCode {
                                mission_record_id = record.id,
                                parts_bar_code = trimmed,
                            });
                        }
                    }

                    if (entities.Count > 0) {
                        totalInserted += _partsBarCodeService.AddBatchBulk(entities);
                    }

                    lastId = records.Last().id;
                    batchCount++;

                    req.OnProgress?.Invoke(new ReimportProgressInfo {
                        Phase = "importing",
                        BatchCount = batchCount,
                        TotalInserted = totalInserted,
                        LastId = lastId,
                        TotalBatches = totalBatches,
                    });
                }
                rsp.InsertedRows = totalInserted;
                logger.Info($"ReimportPartsBarcode done: {batchCount} batches processed, {totalInserted} rows inserted");

                // 4. check sql_execute_record for migration marker
                DBTypes dbType = SystemUtils.GetDBTypes();
                string fileName = dbType switch {
                    DBTypes.MYSQL => "modify_mysql_20250625_1",
                    DBTypes.SQLSERVER => "modify_sqlserver_20250625_1",
                    _ => "modify_sqlite_20250625_1",
                };

                string checkSql = $"select * from sql_execute_record where file_name = '{fileName}' and deleted = {(int) YesOrNo.NO}";
                List<SqlExecuteRecord> existingRecords = _sqlExecuteRecordService.FindBySql(checkSql);

                if (existingRecords.Count == 0) {
                    SqlExecuteRecord newRecord = new() {
                        file_name = fileName,
                    };
                    _sqlExecuteRecordService.AddEntity(newRecord);
                }

                transaction.Commit();
            } catch (Exception ex) {
                if (conn.State == ConnectionState.Open) {
                    transaction.Rollback();
                }
                rsp.ErrorMessage = ex.Message;
            } finally {
                _partsBarCodeService.ReleaseConnection();
                _missionRecordService.ReleaseConnection();
                _sqlExecuteRecordService.ReleaseConnection();
            }

            return rsp;
        }
        #endregion

        #region Mac地址相关
        public AddOrUpdateMacAddressesRsp AddOrUpdateMacAddresses(AddOrUpdateMacAddressesReq req) {
            MacAddressesDTO macAddressesDTO = req.MacAddressesDTO;
            MacAddresses macAddresses = new();
            CommonUtils.ObjectConverter<MacAddressesDTO, MacAddresses>(macAddressesDTO, macAddresses);
            MacAddresses? macAddressesNew = _macAddressesService.InsertOrUpdate(macAddresses);
            if (macAddressesNew != null) {
                macAddressesDTO.id = macAddressesNew.id;
                return new() { MacAddressesDTO = macAddressesDTO };
            }

            return new();
        }
        public FindMacAddressesRsp FindMacAddressesByMacs(FindMacAddressesByMacsReq req) {
            List<string> macs = req.Macs;
            if (macs.Count > 0) {
                string sql = $"select * from {_macAddressesService.TableName} where 1 = 1";
                Dictionary<string, object> parameters = new();
                sql += " and (";
                for (int i = 0; i < macs.Count; i++) {
                    string mac = macs[i];
                    if (i > 0) {
                        sql += " or ";
                    }
                    sql += $"macs like @mac{i}";
                    parameters.Add($"mac{i}", $"%{mac}%");
                }
                sql += ")";

                List<MacAddresses> macAddresses = _macAddressesService.FindBySql(sql, parameters);
                if (macAddresses.Count > 0) {
                    MacAddressesDTO macAddressesDTO = new();
                    CommonUtils.ObjectConverter<MacAddresses, MacAddressesDTO>(macAddresses[0], macAddressesDTO);
                    return new() { MacAddressesDTO = macAddressesDTO };
                }
            }

            return new();
        }
        public FindMacAddressesRsp FindMacAddressesById(FindMacAddressesByIdReq req) {
            string sql = $"select * from {_macAddressesService.TableName} where id = @id";
            Dictionary<string, object> parameters = new();
            parameters.Add("id", $"{req.Id}");

            List<MacAddresses> macAddresses = _macAddressesService.FindBySql(sql, parameters);
            if (macAddresses.Count > 0) {
                MacAddressesDTO macAddressesDTO = new();
                CommonUtils.ObjectConverter<MacAddresses, MacAddressesDTO>(macAddresses[0], macAddressesDTO);
                return new() { MacAddressesDTO = macAddressesDTO };
            }

            return new();
        }
        public UpdateMacsIdsRsp UpdateMacsIds(UpdateMacsIdsReq req) {
            string sqlTemp = "Update {0} set macs_id = @macs_id_to where macs_id = @macs_id_from";
            Dictionary<string, object> parameters = new();
            parameters.Add("macs_id_to", req.IdTo);
            parameters.Add("macs_id_from", req.IdFrom);

            int count = 0;
            List<string> failedTables = new();
            // 条码规则
            count += UpdateMacsIdsInner(_barCodeMatchingRuleService, sqlTemp, parameters, failedTables);
            // 力臂
            count += UpdateMacsIdsInner(_deviceArmService, sqlTemp, parameters, failedTables);
            // 工具
            count += UpdateMacsIdsInner(_deviceToolService, sqlTemp, parameters, failedTables);
            // 通讯设备
            count += UpdateMacsIdsInner(_deviceCommunicationService, sqlTemp, parameters, failedTables);
            // 串口设备
            count += UpdateMacsIdsInner(_deviceSerialPortService, sqlTemp, parameters, failedTables);
            // IO设备
            count += UpdateMacsIdsInner(_deviceIoService, sqlTemp, parameters, failedTables);
            // 产品任务
            count += UpdateMacsIdsInner(_productMissionService, sqlTemp, parameters, failedTables);
            // 站点
            count += UpdateMacsIdsInner(_workstationService, sqlTemp, parameters, failedTables);
            // Outer database config glb
            count += UpdateMacsIdsInner(_outerDatabaseConfigGlbService, sqlTemp, parameters, failedTables);
            // mat_code_map_whyc
            count += UpdateMacsIdsInner(_matCodeMapWhycService, sqlTemp, parameters, failedTables);

            if (failedTables.Count > 0) {
                SystemUtils.ShowWarningPopUp(@$"
存在未转换成功（或没有需要转换的数据）的表，请检查是否需要手动迁移。

*（在此之前请不要进行任何数据修改的操作，推荐将此弹窗消息截图或拍照留痕，方便后续操作）

以下是需要检查的表：
- {string.Join("\n- ", failedTables)}"
                );
            }

            return new() {
                UpdateRows = count,
            };
        }
        private int UpdateMacsIdsInner<T, E>(AServiceBase<T, E> service,
                                             string sql,
                                             object param,
                                             IList<string> failedTables)
            where T : AEntityBase, new()
            where E : AWrapperBase<T> {
            string tableName = service.TableName;
            sql = string.Format(sql, tableName);
            logger.Info($"更新表 [{tableName}]，SQL: {sql}，参数: {JsonConvert.SerializeObject(param)}");

            int count = 0;
            try {
                count = service.ExecuteSql(sql, param);
                logger.Info($"成功更新表 [{tableName}]，影响 {count} 行");
            } catch (Exception ex) {
                logger.Error($"更新表 [{tableName}] 失败", ex);
            }

            if (count == 0) {
                failedTables.Add(tableName);
            }
            return count;
        }
        #endregion

        #region 产品任务相关
        // 查询所有未被删除的产品任务列表
        public QueryProductMissionsRsp QueryProductMissions(QueryProductMissionsReq req) {
            List<ProductMission> missions;

            string sql = $"select * from {_productMissionService.TableName} where deleted = @deleted";
            Dictionary<string, object> parameters = new();
            parameters.Add("deleted", (int) YesOrNo.NO);

            if (req.Role != null && req.Role != Roles.DEVELOPER) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
                missions = _productMissionService.FindBySql(sql, parameters);
            } else {
                missions = _productMissionService.FindBySql(sql, parameters);
            }

            List<ProductMissionDTO> productMissionDTOs = new();
            CommonUtils.ObjectConverter<ProductMission, ProductMissionDTO>(missions, productMissionDTOs);

            return new() {
                ProductMissionsDTOs = productMissionDTOs
            };
        }
        public QueryProductMissionListRsp QueryProductMissionList(QueryProductMissionListReq req) {
            // 先查询任务清单
            List<ProductMission> missions;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            if (role != null && role != Roles.DEVELOPER) {
                string sql = $"select * from {_productMissionService.TableName} where deleted = @deleted and macs_id = @macs_id order by create_time asc";
                Dictionary<string, object> parameters = new();
                parameters.Add("deleted", (int) YesOrNo.NO);
                parameters.Add("macs_id", req.MacsId);
                missions = _productMissionService.FindBySql(sql, parameters);
            } else {
                string sql = $"select * from {_productMissionService.TableName} where deleted = @deleted order by create_time asc";
                missions = _productMissionService.FindBySql(sql, new() { { "@deleted", (int)YesOrNo.NO } });
            }

            // 根据任务清单查询对应的封面 side
            if (missions.Count > 0) {
                List<ProductMissionDTO> productMissionDTOs = new();
                CommonUtils.ObjectConverter<ProductMission, ProductMissionDTO>(missions, productMissionDTOs);

                string sidesSql = $"select * from {_productSideService.TableName} t where mission_id in @mission_ids and deleted = @deleted order by id asc";
                Dictionary<string, object> sideParameters = new() {
                    { "@mission_ids", missions.Select(m => m.id).ToList() },
                    { "@deleted", (int) YesOrNo.NO },
                };
                List<ProductSide> sides = _productSideService.FindBySql(sidesSql, sideParameters);

                string boltsSql = $"select * from {_productBoltService.TableName} where side_id in @side_ids and deleted = @deleted";
                Dictionary<string, object> boltParameters = new() {
                    { "@side_ids", sides.Select(s => s.id).ToList() },
                    { "@deleted", (int) YesOrNo.NO },
                };
                List<ProductBolt> bolts = _productBoltService.FindBySql(boltsSql, boltParameters);

                // 将 sides 组装到对应的 mission 中
                foreach (ProductMissionDTO missionDTO in productMissionDTOs.ToList()) {
                    List<ProductSide> sideTemps = sides.FindAll(side => side.mission_id == missionDTO.id);

                    bool noSide = sideTemps.Count == 0;
                    bool isEditing = req.IsEditing != null && req.IsEditing.Value;
                    bool hasNullImageSide = sideTemps.Find(side => side.image == null || string.IsNullOrEmpty(side.image)) != null;
                    bool hasNullBoltSide = false;
                    foreach (ProductSide side in sideTemps) {
                        bool noBolt = bolts.Find(b => b.side_id == side.id) == null;
                        if (noBolt) {
                            hasNullBoltSide = true;
                            break;
                        }
                    }

                    bool skipScrewPoints = missionDTO.skip_screw_points == (int)YesOrNo.YES;
                    if (noSide || (!isEditing && !skipScrewPoints && (hasNullImageSide || hasNullBoltSide))) {
                        productMissionDTOs.Remove(missionDTO);
                    } else {
                        ProductSideDTO productSideDTO = new();
                        CommonUtils.ObjectConverter<ProductSide, ProductSideDTO>(sideTemps[0], productSideDTO);
                        missionDTO.ProductSides = new() { productSideDTO };
                    }

                    //
                    // ProductSide? sideDTO = sides.Find(side => side.mission_id == missionDTO.id);
                    // if (sideDTO != null) {
                    //     ProductSideDTO productSideDTO = new();
                    //     CommonUtils.ObjectConverter<ProductSide, ProductSideDTO>(sideDTO, productSideDTO);
                    //     missionDTO.ProductSides = new() { productSideDTO };
                    // } else {
                    //     productMissionDTOs.Remove(missionDTO);
                    // }
                }

                return new(productMissionDTOs);
            }

            return new(new());
        }
        public QueryProductMissionDetailRsp QueryProductMissionDetail(QueryProductMissionDetailReq req) {
            // 先查询任务
            ProductMission? productMission = null;
            if (req.MissionId != -1) {
                productMission = _productMissionService.FindById(req.MissionId);
            } else if (!string.IsNullOrEmpty(req.MissionName)) {
                Dictionary<string, object> parameters = new();
                parameters.Add("name", req.MissionName);
                parameters.Add("deleted", (int) YesOrNo.NO);
                var productMissions = _productMissionService
                                        .FindBySql($"select * from {_productMissionService.TableName} where name = @name and deleted = @deleted", parameters);
                if (productMissions != null && productMissions.Count > 0) {
                    productMission = productMissions[0];
                }
            }
            if (productMission != null) {
                ProductMissionDTO productMissionDTO = new();
                CommonUtils.ObjectConverter<ProductMission, ProductMissionDTO>(productMission, productMissionDTO);

                List<ProductSide> sides = _productSideService.FindBySql($"select * from {_productSideService.TableName} where mission_id = @mission_id", new() { { "@mission_id", productMission.id } }).ToList();
                sides = sides.Where(s => s.deleted != (int) YesOrNo.YES).ToList();
                List<ProductBolt> bolts = new();
                if (sides.Count > 0) {
                    bolts = _productBoltService.FindBySql($"select * from {_productBoltService.TableName} where side_id in @side_ids", new() { { "@side_ids", sides.Select(s => s.id).ToList() } }).ToList();
                    bolts = bolts.Where(b => b.deleted != (int) YesOrNo.YES).ToList();
                }

                // 将 sides, bolts 组装到 mission 中
                List<ProductSideDTO> productSideDTOs = new();
                CommonUtils.ObjectConverter<ProductSide, ProductSideDTO>(sides.Where(m => m.mission_id == productMissionDTO.id).ToList(), productSideDTOs);
                productMissionDTO.ProductSides = productSideDTOs;
                productSideDTOs.ForEach(sideDTO => {
                    List<ProductBoltDTO> productBoltDTOs = new();
                    CommonUtils.ObjectConverter<ProductBolt, ProductBoltDTO>(bolts.Where(m => m.side_id == sideDTO.id).ToList(), productBoltDTOs);
                    sideDTO.Bolts = productBoltDTOs;
                });

                logger.Info($"Result of QueryProductMissionDetail: {JsonConvert.SerializeObject(productMissionDTO)}");
                return new() {
                    ProductMissionDTO = productMissionDTO
                };
            }
            return new();
        }
        // 新增或修改任务
        public AddOrUpdateProductMissionRsp AddOrUpdateProductMission(AddOrUpdateProductMissionReq req) {
            AddOrUpdateProductMissionRsp rsp = new();
            // 使用同一个connection确保当前所有操作都在同一个事务下
            using DbConnection conn = DbConnector.GetConnection();
            // 开启事务
            DbTransaction transaction = conn.BeginTransaction();
            // Set connection and transaction into every service
            _productMissionService.UseConnection(conn, transaction);
            _productSideService.UseConnection(conn, transaction);
            _productBoltService.UseConnection(conn, transaction);
            try {
                ProductMissionDTO missionDTOReq = req.ProductMissionDTO;
                ProductMission? mission = _productMissionService.FindById(missionDTOReq.id);
                if (mission == null) {
                    mission = new();
                }
                // 将请求中的数据转移到entity中
                CommonUtils.ObjectConverter<ProductMissionDTO, ProductMission>(missionDTOReq, mission);
                string checkSql = $"select id from {_productMissionService.TableName} " +
                    "where deleted = @deleted and macs_id = @macs_id and name = @name and id != @id";
                List<ProductMission> existing = _productMissionService.FindBySql(checkSql, new Dictionary<string, object> {
                    {"deleted", (int)YesOrNo.NO},
                    {"macs_id", mission.macs_id},
                    {"name", mission.name},
                    {"id", mission.id}
                });
                if (existing.Count > 0) {
                    rsp.RsponseCode = HttpResponseCode.ERROR;
                    rsp.RsponseMessage = "任务名称已存在，请修改";
                    transaction.Rollback();
                    return rsp;
                }
                // 执行插入或者更新操作
                mission = _productMissionService.InsertOrUpdate(mission);

                // 判断是否成功保存到数据库
                if (mission != null) {
                    ProductMissionDTO missionDTORsp = new();
                    // 将保存好的数据放到rsp中
                    CommonUtils.ObjectConverter<ProductMission, ProductMissionDTO>(mission, missionDTORsp);

                    // 如果有产品面信息，则存起来
                    if (missionDTOReq.ProductSides != null) {
                        missionDTORsp.ProductSides = AddOrUpdateProductSides(mission.id, missionDTOReq.ProductSides);
                    }
                    rsp.ProductMissionDTO = missionDTORsp;
                } else {
                    throw new DataException("Insert or Update ProductMission failed, please check.");
                }

                // 保存数据，结束事务
                transaction.Commit();
            } catch (Exception e) {
                logger.Error("AddProductMission error: " + e);
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = e.Message;

                transaction.Rollback();
            } finally {
                _productMissionService.ReleaseConnection();
                _productSideService.ReleaseConnection();
                _productBoltService.ReleaseConnection();
            }
            return rsp;
        }
        private List<ProductSideDTO> AddOrUpdateProductSides(int missionId, List<ProductSideDTO> sideDTOsReq) {
            List<ProductSideDTO> sideDTOsRsp = new();
            foreach (ProductSideDTO sideDTOReq in sideDTOsReq) {
                ProductSide? side = _productSideService.FindById(sideDTOReq.id);
                if (side == null) {
                    side = new();
                }
                // 将请求中的数据转移到eneity中
                CommonUtils.ObjectConverter<ProductSideDTO, ProductSide>(sideDTOReq, side);
                side.mission_id = missionId;
                // 执行插入或者更新操作
                side = _productSideService.InsertOrUpdate(side);

                // 判断是否成功存入数据库
                if (side != null) {
                    ProductSideDTO sideRsp = new();
                    // 将保存好的数据放到rsp中
                    CommonUtils.ObjectConverter<ProductSide, ProductSideDTO>(side, sideRsp);
                    if (sideDTOReq.Bolts != null) {
                        sideRsp.Bolts = AddOrUpdateProductBolts(side.id, sideDTOReq.Bolts);
                    }
                    sideDTOsRsp.Add(sideRsp);
                } else {
                    throw new DataException("Insert or Update ProductSide failed, please check.");
                }
            }
            return sideDTOsRsp;
        }
        private List<ProductBoltDTO> AddOrUpdateProductBolts(int sideId, List<ProductBoltDTO> boltDTOsReq) {
            List<ProductBoltDTO> boltDTOsRsp = new();
            foreach (ProductBoltDTO boltDTOReq in boltDTOsReq) {
                ProductBoltDTO boltRsp = new();
                ProductBolt? bolt = _productBoltService.FindById(boltDTOReq.id);
                if (bolt == null) {
                    bolt = new();
                }
                // 将请求中的数据转移到eneity中
                CommonUtils.ObjectConverter<ProductBoltDTO, ProductBolt>(boltDTOReq, bolt);
                bolt.side_id = sideId;
                // 执行插入或者更新操作
                bolt = _productBoltService.InsertOrUpdate(bolt);

                // 判断是否成功存入数据库
                if (bolt != null) {
                    // 将保存好的数据放到rsp中
                    CommonUtils.ObjectConverter<ProductBolt, ProductBoltDTO>(bolt, boltRsp);
                    boltDTOsRsp.Add(boltRsp);
                } else {
                    throw new DataException("Insert or Update ProductBolt failed, please check.");
                }
            }
            return boltDTOsRsp;
        }
        // 删除任务
        public DeleteProductMissionRsp DeleteProductMission(DeleteProductMissionReq req) {
            DeleteProductMissionRsp rsp = new();
            ProductMission productMission = new();
            CommonUtils.ObjectConverter<ProductMissionDTO, ProductMission>(req.ProductMissionDTO, productMission);
            if (!_productMissionService.DeleteEntity(productMission)) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = "Delete failed, don't know what happened.";
            }
            return rsp;
        }
        #endregion

        #region 站点（或者叫工作站、工位？）相关
        // 查询站点列表
        public QueryWorkstationListRsp QueryWorkstationList(QueryWorkstationListReq req) {
            List<Workstation> workstations;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            if (role != null && role != Roles.DEVELOPER) {
                string sql = $"select * from {_workstationService.TableName} where deleted = @deleted and macs_id = @macs_id";
                Dictionary<string, object> parameters = new();
                parameters.Add("deleted", (int) YesOrNo.NO);
                parameters.Add("macs_id", req.MacsId);
                workstations = _workstationService.FindBySql(sql, parameters);
            } else {
                workstations = _workstationService.QueryListWithoutUserId();
            }

            List<WorkstationDTO> workstationDTOs = new();
            CommonUtils.ObjectConverter<Workstation, WorkstationDTO>(workstations, workstationDTOs);

            foreach (WorkstationDTO dto in workstationDTOs) {
                if (dto.tool_id != null) {
                    DeviceTool? tool = _deviceToolService.FindById(dto.tool_id.Value);
                    if (tool != null) {
                        dto.tool_name = tool.name;
                        dto.tool_description = tool.description;
                        dto.tool_ip = tool.ip;
                        dto.tool_port = tool.port;
                        dto.tool_type = tool.type;
                    }
                }
                if (dto.arm_id != null) {
                    DeviceArm? arm = _deviceArmService.FindById(dto.arm_id.Value);
                    if (arm != null) {
                        dto.arm_name = arm.name;
                        dto.arm_description = arm.description;
                        dto.arm_ip = arm.ip;
                        dto.arm_port = arm.port;
                        dto.arm_type = arm.type;
                    }
                }
                if (dto.serial_port_id != null) {
                    DeviceSerialPort? serial_port = _deviceSerialPortService.FindById(dto.serial_port_id.Value);
                    if (serial_port != null) {
                        dto.serial_port_name = serial_port.name;
                        dto.serial_port_description = serial_port.description;
                        dto.serial_port_port_name = serial_port.port_name;
                        dto.serial_port_baud_rate = serial_port.baud_rate;
                        dto.serial_port_data_bit = serial_port.data_bit;
                        dto.serial_port_parity = serial_port.parity;
                        dto.serial_port_stop_bit = serial_port.stop_bit;
                        dto.serial_port_data_type = serial_port.data_type;
                        dto.serial_port_type = serial_port.type;
                    }
                }
                if (dto.communication_id != null) {
                    DeviceCommunication? communication = _deviceCommunicationService.FindById(dto.communication_id.Value);
                    if (communication != null) {
                        dto.communication_name = communication.name;
                        dto.communication_description = communication.description;
                        dto.communication_ip = communication.ip;
                        dto.communication_port = communication.port;
                        dto.communication_type = communication.type;
                    }
                }
            }

            return new() {
                WorkstationsDTOs = workstationDTOs,
            };
        }
        // 新增或修改站点
        public AddOrUpdateWorkstationRsp AddOrUpdateWorkstation(AddOrUpdateWorkstationReq req) {
            WorkstationDTO workstationDTO = req.WorkstationDTO;
            Workstation workstation = new();
            CommonUtils.ObjectConverter<WorkstationDTO, Workstation>(workstationDTO, workstation);
            Workstation? workstationNew = _workstationService.InsertOrUpdate(workstation);

            AddOrUpdateWorkstationRsp rsp = new();
            if (workstationNew != null) {
                workstationDTO.id = workstationNew.id;
                rsp.WorkstationDTO = workstationDTO;
            } else {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！";
                rsp.WorkstationDTO = workstationDTO;
            }

            return rsp;
        }
        // 删除站点
        public DeleteWorkstationByIdsRsp DeleteWorkstation(DeleteWorkstationByIdsReq req) {
            int deletedRows = _workstationService.DeleteByIds(req.Ids);

            DeleteWorkstationByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        // 根据任务记录 ids 查询对应的站点id和站点名称（双源合并: operation_data + mission_record）
        public QueryWorkstationInfoByMissionRecordIdsRsp QueryWorkstationInfoByMissionRecordIds(QueryWorkstationInfoByMissionRecordIdsReq req) {
            Dictionary<int, Dictionary<int, string>> workstationInfos = new();
            if (req.MissionRecordIds.Count > 0) {
                // 源1: operation_data — 有拧紧数据的记录（向后兼容）
                workstationInfos = _operationDataService.GetWorkstationInfoByMissionRecordIds(req.MissionRecordIds);

                // 源2: mission_record — 跳过螺丝点位等无拧紧数据的记录
                string sqlMr = $"select id, workstation_id from {_missionRecordService.TableName} " +
                               "where id in @ids and workstation_id is not null and deleted = @deleted";
                var mrList = _missionRecordService.FindBySql(sqlMr,
                    new() { { "ids", req.MissionRecordIds }, { "deleted", (int)YesOrNo.NO } });

                foreach (var mr in mrList) {
                    if (mr.workstation_id != null) {
                        if (!workstationInfos.TryGetValue(mr.id, out var inner)) {
                            workstationInfos[mr.id] = new() { { mr.workstation_id.Value, "" } };
                        } else if (!inner.ContainsKey(mr.workstation_id.Value)) {
                            inner[mr.workstation_id.Value] = "";
                        }
                    }
                }

                // 根据所有 workstation_ids 查询到每个 id 对应的 name（后续逻辑不变）
                List<int> workstationIds = new();
                workstationInfos.Values.ToList().ForEach(dict => workstationIds.AddRange(dict.Keys));
                Dictionary<int, string> workstationInfo = _workstationService.GetWorkstationNamesByIds(workstationIds);
                foreach (var dict in workstationInfos.Values) {
                    foreach (var pair in dict) {
                        if (workstationInfo.ContainsKey(pair.Key)) {
                            dict[pair.Key] = workstationInfo[pair.Key];
                        }
                    }
                }
            }

            return new(workstationInfos);
        }
        #endregion

        #region 任务记录相关
        // 查询任务记录列表
        public QueryMissionRecordListRsp QueryMissionRecordList(QueryMissionRecordListReq req) {
            // FORCE INDEX (PRIMARY) ensures MySQL scans mr in PK order for ORDER BY id LIMIT.
            // Do NOT force index for COUNT — let the optimizer choose the best plan for the aggregate.
            bool isMysql = SystemUtils.GetDBTypes() == DBTypes.MYSQL;
            string fromClause = isMysql
                ? $"{_missionRecordService.TableName} mr FORCE INDEX (PRIMARY)"
                : $"{_missionRecordService.TableName} mr";
            string fromClauseNoForce = $"{_missionRecordService.TableName} mr";

            // Resolve workstation filter into Ids to keep SQL simple and index-friendly.
            // Dual-source: mission_record.workstation_id (new data) + operation_data (history).
            if (req.WorkstationId != null && (req.Ids == null || req.Ids.Count == 0)) {
                var idSet = new HashSet<int>();

                // Source 1: mission_record with matching workstation_id
                string sqlMrWs = $"select id from {_missionRecordService.TableName} " +
                                 "where workstation_id = @ws_id and deleted = @ws_del";
                var mrList = _missionRecordService.FindBySql(sqlMrWs,
                    new() { { "ws_id", req.WorkstationId.Value }, { "ws_del", (int)YesOrNo.NO } });
                foreach (var mr in mrList) idSet.Add(mr.id);

                // Source 2: mission_record_ids from operation_data for this workstation
                string sqlOdWs = $"select distinct mission_record_id from {_operationDataService.TableName} " +
                                 "where workstation_id = @ws_id and deleted = @ws_del and mission_record_id is not null";
                var odList = _operationDataService.FindBySql(sqlOdWs,
                    new() { { "ws_id", req.WorkstationId.Value }, { "ws_del", (int)YesOrNo.NO } });
                foreach (var od in odList) {
                    if (od.mission_record_id != null) idSet.Add(od.mission_record_id.Value);
                }

                req.Ids = idSet.ToList();
            }

            string sql = $@"
        SELECT mr.*,
               pm.name AS mission_name,
               pm.is_challenge_mission
        FROM {fromClause}
        LEFT JOIN {_productMissionService.TableName} pm
            ON mr.mission_id = pm.id AND pm.deleted = {(int)YesOrNo.NO}
        WHERE mr.{_missionRecordService.ConditionWithoutUserId}";

            Dictionary<string, object> parameters = new();
            string condition = "";

            if (req.Ids != null && req.Ids.Count > 0) {
                condition += " and mr.id in @ids";
                parameters.Add("ids", req.Ids);
            } else if (req.WorkstationId != null && req.Ids != null && req.Ids.Count == 0) {
                // No matching mission records for this workstation → force empty result
                condition += " and 1 = 0";
            }
            if (req.Date != null) {
                condition += " and mr.create_time between @date1 and @date2";
                parameters.Add("date1", req.Date.Value.Date.ToString("yyyy-MM-dd HH:mm:ss"));
                parameters.Add("date2", req.Date.Value.Date.AddDays(1).AddSeconds(-1).ToString("yyyy-MM-dd HH:mm:ss"));
            }
            if (req.UserId != null) {
                condition += " and mr.user_id = @userId";
                parameters.Add("userId", req.UserId.Value);
            }
            if (req.MissionId != null) {
                condition += " and mr.mission_id = @mission_id";
                parameters.Add("mission_id", req.MissionId.Value);
            }
            if (req.ProductBatch != null) {
                condition += " and mr.product_batch = @product_batch";
                parameters.Add("product_batch", req.ProductBatch);
            }
            if (req.ProductBarCode != null) {
                condition += " and mr.product_bar_code like @product_bar_code";
                parameters.Add("product_bar_code", $"%{req.ProductBarCode}%");
            }
            if (req.PartsBarCode != null) {
                condition += " and mr.parts_bar_code like @parts_bar_code";
                parameters.Add("parts_bar_code", $"%{req.PartsBarCode}%");
            }
            if (req.CreateTimeMin != null && req.CreateTimeMax != null) {
                condition += " and mr.create_time between @ct_min and @ct_max";
                parameters.Add("ct_min", req.CreateTimeMin.Value.Date.ToString("yyyy-MM-dd HH:mm:ss"));
                parameters.Add("ct_max", req.CreateTimeMax.Value.Date.AddDays(1).AddSeconds(-1).ToString("yyyy-MM-dd HH:mm:ss"));
            }
            if (req.MissionName != null || req.IsChallengeMission != null) {
                if (req.MissionName != null) {
                    condition += " and pm.name like @mission_name";
                    parameters.Add("mission_name", $"%{req.MissionName}%");
                }
                if (req.IsChallengeMission != null) {
                    condition += " and pm.is_challenge_mission = @is_challenge";
                    parameters.Add("is_challenge", req.IsChallengeMission.Value ? (int)YesOrNo.YES : (int)YesOrNo.NO);
                }
            }

            int totalCount = 0;
            if (req.AfterId == null) {
                string countSql = $@"
            SELECT count(*)
            FROM {fromClauseNoForce}
            LEFT JOIN {_productMissionService.TableName} pm
                ON mr.mission_id = pm.id AND pm.deleted = {(int)YesOrNo.NO}
            WHERE mr.{_missionRecordService.ConditionWithoutUserId} {condition}";
                totalCount = _missionRecordService.ExecuteScalar(countSql, parameters);
            }

            condition += BuildPaginationClause(req.Page ?? 1, req.PageSize ?? 20, req.AfterId, "mr.id", parameters: parameters);

            List<MissionRecordDTO> missionRecordDTOs = new();
            string finalSql = sql + condition;
            logger.Info($"QueryMissionRecordList sql: [{finalSql}], params: [{string.Join(",", parameters.Select(p => $"{p.Key}={p.Value}"))}]");
            using (DbConnection conn = DbConnector.GetConnection()) {
                missionRecordDTOs = conn.Query<MissionRecordDTO>(finalSql, parameters).ToList();
            }
            logger.Info($"QueryMissionRecordList result count: {missionRecordDTOs.Count}");

            return new() {
                MissionRecordDTOs = missionRecordDTOs,
                TotalCount = totalCount,
            };
        }
        // 新增或修改任务记录
        public AddOrUpdateMissionRecordRsp AddOrUpdateMissionRecord(AddOrUpdateMissionRecordReq req) {
            MissionRecordDTO missionRecordDTO = req.MissionRecordDTO;
            MissionRecord missionRecord = new();
            CommonUtils.ObjectConverter<MissionRecordDTO, MissionRecord>(missionRecordDTO, missionRecord);
            MissionRecord? missionRecordNew = _missionRecordService.InsertOrUpdate(missionRecord);

            AddOrUpdateMissionRecordRsp rsp = new();
            if (missionRecordNew != null) {
                missionRecordDTO.id = missionRecordNew.id;
                rsp.MissionRecordDTO = missionRecordDTO;
            } else {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！";
                rsp.MissionRecordDTO = missionRecordDTO;
            }

            return rsp;
        }
        // 检查当前条码是否存在于任务记录表中，用于判断是否需要返工
        public CheckIfBarCodeExistsInMissionRecordRsp CheckIfBarCodeExistsInMissionRecord(CheckIfBarCodeExistsInMissionRecordReq req) {
            string sql;
            Dictionary<string, object> parameters = new();

            if (req.MissionId != null) {
                sql = $"select 1 from {_missionRecordService.TableName} where mission_id = @mission_id";
                parameters.Add("mission_id", req.MissionId.Value);
            } else {
                sql = $"select 1 from {_missionRecordService.TableName} where 1=1";
            }

            if (req.MissionResult != null) {
                sql += " and mission_result = @mission_result";
                parameters.Add("mission_result", req.MissionResult);
            }

            if (req.ProductBarCode != null) {
                sql += " and product_bar_code = @product_bar_code";
                parameters.Add("product_bar_code", req.ProductBarCode);
            }
            if (req.PartsBarCode != null) {
                sql += " and parts_bar_code like @parts_bar_code";
                parameters.Add("parts_bar_code", $"%{req.PartsBarCode}%");
            }

            if (req.ExcludeMissionIds != null && req.ExcludeMissionIds.Count > 0) {
                sql += $" and mission_id not in ({string.Join(",", req.ExcludeMissionIds)})";
            }

            List<MissionRecord> missionRecords = _missionRecordService.FindBySql(sql, parameters);
            CheckIfBarCodeExistsInMissionRecordRsp rsp = new() {
                Yes = missionRecords.Count > 0,
            };
            if (rsp.Yes) {
                CommonUtils.ObjectConverter<MissionRecord, MissionRecordDTO>(missionRecords[0], rsp.MissionRecordDTO);
            }
            return rsp;
        }
        // 查询最新一条任务记录，用于获取其产品批次，作回填使用
        public QueryLatestMissionRecordRsp QueryLatestMissionRecord(QueryLatestMissionRecordReq req) {
            string sql = $"select * from {_missionRecordService.TableName} order by id desc";
            List<MissionRecord> missionRecords = _missionRecordService.FindBySql(sql);
            QueryLatestMissionRecordRsp rsp = new();
            if (missionRecords.Count > 0) {
                List<MissionRecordDTO>? missionRecordDTOs = new();
                CommonUtils.ObjectConverter<MissionRecord, MissionRecordDTO>(missionRecords, missionRecordDTOs);
                rsp.MissionRecordDTO = missionRecordDTOs[0];
            }
            return rsp;
        }
        // 根据站点 ids 查询对应的任务记录列表（双源合并: operation_data + mission_record）
        public QueryMissionRecordsByWorkstationIdsRsp QueryMissionRecordsByWorkstationIds(QueryMissionRecordsByWorkstationIdsReq req) {
            var result = new Dictionary<int, List<int>>();
            if (req.WorkstationIds.Count > 0) {
                // 源1: operation_data — 有拧紧数据的任务（向后兼容）
                result = _operationDataService.GetMissionRecordIdsByWorkstationIds(req.WorkstationIds);

                // 源2: mission_record — 跳过螺丝点位等无拧紧数据的任务
                string sqlMr = $"select id, workstation_id from {_missionRecordService.TableName} " +
                               "where workstation_id in @ids and deleted = @deleted";
                var mrList = _missionRecordService.FindBySql(sqlMr,
                    new() { { "ids", req.WorkstationIds }, { "deleted", (int)YesOrNo.NO } });

                foreach (var mr in mrList) {
                    if (mr.workstation_id != null) {
                        if (!result.TryGetValue(mr.workstation_id.Value, out var list)) {
                            result[mr.workstation_id.Value] = new() { mr.id };
                        } else if (!list.Contains(mr.id)) {
                            list.Add(mr.id);
                        }
                    }
                }
            }
            return new(result);
        }
        #endregion

        #region 物料条码相关
        public AddOrUpdatePartsBarCodeRsp AddOrUpdatePartsBarCode(AddOrUpdatePartsBarCodeReq req) {
            PartsBarCode partsBarCode = new();
            CommonUtils.ObjectConverter<PartsBarCodeDTO, PartsBarCode>(req.PartsBarCodeDTO, partsBarCode);

            partsBarCode = _partsBarCodeService.InsertOrUpdate(partsBarCode);
            if (partsBarCode != null) {
                PartsBarCodeDTO partsBarCodeDTO = new();
                CommonUtils.ObjectConverter<PartsBarCode, PartsBarCodeDTO>(partsBarCode, partsBarCodeDTO);
                return new AddOrUpdatePartsBarCodeRsp(partsBarCodeDTO);
            } else {
                return new AddOrUpdatePartsBarCodeRsp(null) {
                    RsponseCode = HttpResponseCode.ERROR,
                    RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！"
                };
            }
        }
        public CheckPartsBarCodeRsp CheckPartsBarCode(CheckPartsBarCodeReq req) {
            string sql = $"select * from {_partsBarCodeService.TableName} where parts_bar_code = @parts_bar_code";
            Dictionary<string, object> parameters = new();
            parameters.Add("parts_bar_code", req.PartsBarCode);

            List<PartsBarCode> partsBarCodes = _partsBarCodeService.FindBySql(sql, parameters);
            if (partsBarCodes.Count > 0) {
                // 跨配方：只要有记录即视为重码
                if (req.MissionId == null) {
                    return new CheckPartsBarCodeRsp(true);
                }

                string sql2 = $"select distinct(mission_id) from {_missionRecordService.TableName} where id in @id";
                Dictionary<string, object> parameters2 = new();
                parameters2.Add("id", partsBarCodes.Select(p => p.mission_record_id).Distinct().ToList());

                List<MissionRecord> missionRecords = _missionRecordService.FindBySql(sql2, parameters2);
                if (missionRecords.Count > 0) {
                    return new CheckPartsBarCodeRsp(missionRecords.Select(m => m.mission_id).ToList().IndexOf(req.MissionId.Value) != -1);
                }
            }

            return new CheckPartsBarCodeRsp(false);
        }
        #endregion

        #region 拧紧数据相关
        public QueryOperationDataListRsp QueryOperationDataList(QueryOperationDataListReq req) {
            string sql = $"select * from {_operationDataService.TableName} where {_operationDataService.ConditionWithoutUserId}";
            Dictionary<string, object> parameters = new();

            string condition = "";
            if (req.UserId != null) {
                condition += " and user_id = @user_id";
                parameters.Add("user_id", req.UserId.Value);
            }
            if (req.MissionRecordId != null) {
                condition += " and mission_record_id = @mission_record_id";
                parameters.Add("mission_record_id", req.MissionRecordId.Value);
            }
            if (req.VinNumber != null) {
                condition += " and vin_number like @vin_number";
                parameters.Add("vin_number", $"%{req.VinNumber}%");
            }
            if (req.WorkstationId != null) {
                condition += " and workstation_id = @workstation_id";
                parameters.Add("workstation_id", req.WorkstationId.Value);
            }
            if (req.CreateTimeMin != null && req.CreateTimeMax != null) {
                condition += " and create_time between @ct_min and @ct_max";
                parameters.Add("ct_min", req.CreateTimeMin.Value.Date.ToString("yyyy-MM-dd HH:mm:ss"));
                parameters.Add("ct_max", req.CreateTimeMax.Value.Date.AddDays(1).AddSeconds(-1).ToString("yyyy-MM-dd HH:mm:ss"));
            }

            int totalCount = 0;
            if (req.AfterId == null) {
                string countSql = $"select count(*) from {_operationDataService.TableName} where {_operationDataService.ConditionWithoutUserId} {condition}";
                totalCount = _operationDataService.ExecuteScalar(countSql, parameters);
            }
            condition += BuildPaginationClause(req.Page ?? 1, req.PageSize ?? 20, req.AfterId, parameters: parameters);

            string joinedSql = $"select o.*, m.parts_bar_code from ({sql} {condition}) o left join {_missionRecordService.TableName} m on o.mission_record_id = m.id";
            List<OperationData> operationDatas = _operationDataService.FindBySql(joinedSql, parameters);
            List<OperationDataDTO> operationDataDTOs = new();
            CommonUtils.ObjectConverter<OperationData, OperationDataDTO>(operationDatas, operationDataDTOs);

            return new(operationDataDTOs) {
                TotalCount = totalCount,
            };
        }
        public AddOrUpdateOperationDataRsp AddOrUpdateOperationData(AddOrUpdateOperationDataReq req) {
            OperationData operationData = new();
            CommonUtils.ObjectConverter<OperationDataDTO, OperationData>(req.OperationDataDTO, operationData);

            operationData = _operationDataService.InsertOrUpdate(operationData);
            if (operationData != null) {
                OperationDataDTO curveDataDTO = new();
                CommonUtils.ObjectConverter<OperationData, OperationDataDTO>(operationData, curveDataDTO);
                return new AddOrUpdateOperationDataRsp(curveDataDTO);
            } else {
                return new AddOrUpdateOperationDataRsp(null) {
                    RsponseCode = HttpResponseCode.ERROR,
                    RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！"
                };
            }
        }
        public BatchAddOperationDataRsp BatchAddOperationData(BatchAddOperationDataReq req) {
            List<OperationDataDTO> operationDataDTOs = req.OperationDataDTOs;
            List<OperationData> operationDatas = new();
            CommonUtils.ObjectConverter<OperationDataDTO, OperationData>(operationDataDTOs, operationDatas);
            int num = _operationDataService.AddBatch(operationDatas);

            return new() {
                Num = num,
            };
        }
        public FindOperationDataByIdRsp FindOperationDataById(FindOperationDataByIdReq req) {
            OperationData? operationData = _operationDataService.FindById(req.Id);
            OperationDataDTO? operationDataDTO = null;

            if (operationData != null) {
                operationDataDTO = new();
                CommonUtils.ObjectConverter<OperationData, OperationDataDTO>(operationData, operationDataDTO);
            }

            return new FindOperationDataByIdRsp(operationDataDTO);
        }
        #endregion

        #region 曲线数据相关
        public AddOrUpdateCurveDataRsp AddOrUpdateCurveData(AddOrUpdateCurveDataReq req) {
            CurveData curveData = new();
            CommonUtils.ObjectConverter<CurveDataDTO, CurveData>(req.CurveDataDTO, curveData);

            curveData = _curveDataService.InsertOrUpdate(curveData);
            if (curveData != null) {
                CurveDataDTO curveDataDTO = new();
                CommonUtils.ObjectConverter<CurveData, CurveDataDTO>(curveData, curveDataDTO);
                return new AddOrUpdateCurveDataRsp(curveDataDTO);
            } else {
                return new AddOrUpdateCurveDataRsp(null) {
                    RsponseCode = HttpResponseCode.ERROR,
                    RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！"
                };
            }
        }
        public FindCurveDataByOperationDataIdRsp FindCurveDataByOperationDataId(FindCurveDataByOperationDataIdReq req) {
            List<CurveData> curveDatas = _curveDataService.QueryDataByOperationDataId(req.OperationDataId);
            List<CurveDataDTO> curveDataDTOs = new();
            CommonUtils.ObjectConverter<CurveData, CurveDataDTO>(curveDatas, curveDataDTOs);

            return new FindCurveDataByOperationDataIdRsp(curveDataDTOs);
        }
        #endregion

        #region 力臂相关
        // 查询力臂列表
        public QueryDeviceArmListRsp QueryDeviceArmList(QueryDeviceArmListReq req) {
            List<DeviceArm> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_deviceArmService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            // 如果是为了启动线程而查询则不需要考虑权限，一定要检查mac地址，并且被删掉的数据也要查询
            if (req.ForTask) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            // 不是为了线程查询，则需要考虑权限，并且不查询已被删除的数据
            else {
                sql += " and deleted = @deleted";
                parameters.Add("deleted", (int) YesOrNo.NO);
                // 不是管理员就需要检查mac地址
                if (role != null && role != Roles.DEVELOPER) {
                    sql += " and macs_id = @macs_id";
                    parameters.Add("macs_id", req.MacsId);
                }
            }
            deviceCategories = _deviceArmService.FindBySql(sql, parameters);

            List<DeviceArmDTO> deviceArmDTOs = new();
            CommonUtils.ObjectConverter<DeviceArm, DeviceArmDTO>(deviceCategories, deviceArmDTOs);

            return new() {
                DeviceArmDTOs = deviceArmDTOs,
            };
        }
        // 新增或修改力臂
        public AddOrUpdateDeviceArmRsp AddOrUpdateDeviceArm(AddOrUpdateDeviceArmReq req) {
            DeviceArmDTO deviceArmDTO = req.DeviceArmDTO;
            DeviceArm deviceArm = new();
            CommonUtils.ObjectConverter<DeviceArmDTO, DeviceArm>(deviceArmDTO, deviceArm);
            DeviceArm? deviceArmNew = _deviceArmService.InsertOrUpdate(deviceArm);

            AddOrUpdateDeviceArmRsp rsp = new();
            if (deviceArmNew != null) {
                deviceArmDTO.id = deviceArmNew.id;
                rsp.DeviceArmDTO = deviceArmDTO;
            } else {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = "保存失败：数据库操作失败，请检查日志或联系管理员！";
                rsp.DeviceArmDTO = deviceArmDTO;
            }

            return rsp;
        }
        // 删除力臂
        public DeleteDeviceArmByIdsRsp DeleteDeviceArm(DeleteDeviceArmByIdsReq req) {
            int deletedRows = _deviceArmService.DeleteByIds(req.Ids);

            DeleteDeviceArmByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        #endregion

        #region 工具相关
        // 查询工具列表
        public QueryDeviceToolListRsp QueryDeviceToolList(QueryDeviceToolListReq req) {
            List<DeviceTool> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_deviceToolService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            // 如果是为了启动线程而查询则不需要考虑权限，一定要检查mac地址，并且被删掉的数据也要查询
            if (req.ForTask) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            // 不是为了线程查询，则需要考虑权限，并且不查询已被删除的数据
            else {
                sql += " and deleted = @deleted";
                parameters.Add("deleted", (int) YesOrNo.NO);
                // 不是管理员就需要检查mac地址
                if (role != null && role != Roles.DEVELOPER) {
                    sql += " and macs_id = @macs_id";
                    parameters.Add("macs_id", req.MacsId);
                }
            }
            deviceCategories = _deviceToolService.FindBySql(sql, parameters);

            List<DeviceToolDTO> deviceToolDTOs = new();
            CommonUtils.ObjectConverter<DeviceTool, DeviceToolDTO>(deviceCategories, deviceToolDTOs);

            return new() {
                DeviceToolDTOs = deviceToolDTOs,
            };
        }
        // 新增或修改工具
        public AddOrUpdateDeviceToolRsp AddOrUpdateDeviceTool(AddOrUpdateDeviceToolReq req) {
            DeviceToolDTO deviceToolDTO = req.DeviceToolDTO;
            DeviceTool deviceTool = new();
            CommonUtils.ObjectConverter<DeviceToolDTO, DeviceTool>(deviceToolDTO, deviceTool);
            DeviceTool? deviceToolNew = _deviceToolService.InsertOrUpdate(deviceTool);
            if (deviceToolNew != null) {
                deviceToolDTO.id = deviceToolNew.id;
            }

            return new() {
                DeviceToolDTO = deviceToolDTO,
            };
        }
        // 删除工具
        public DeleteDeviceToolByIdsRsp DeleteDeviceTool(DeleteDeviceToolByIdsReq req) {
            int deletedRows = _deviceToolService.DeleteByIds(req.Ids);

            DeleteDeviceToolByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        #endregion

        #region 串口设备相关
        // 查询串口设备列表
        public QueryDeviceSerialPortListRsp QueryDeviceSerialPortList(QueryDeviceSerialPortListReq req) {
            List<DeviceSerialPort> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_deviceSerialPortService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            // 如果是为了启动线程而查询则不需要考虑权限，一定要检查mac地址，并且被删掉的数据也要查询
            if (req.ForTask) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            // 不是为了线程查询，则需要考虑权限，并且不查询已被删除的数据
            else {
                sql += " and deleted = @deleted";
                parameters.Add("deleted", (int) YesOrNo.NO);
                // 不是管理员就需要检查mac地址
                if (role != null && role != Roles.DEVELOPER) {
                    sql += " and macs_id = @macs_id";
                    parameters.Add("macs_id", req.MacsId);
                }
            }
            deviceCategories = _deviceSerialPortService.FindBySql(sql, parameters);

            List<DeviceSerialPortDTO> deviceSerialPortDTOs = new();
            CommonUtils.ObjectConverter<DeviceSerialPort, DeviceSerialPortDTO>(deviceCategories, deviceSerialPortDTOs);

            return new() {
                DeviceSerialPortDTOs = deviceSerialPortDTOs,
            };
        }
        // 新增或修改串口设备
        public AddOrUpdateDeviceSerialPortRsp AddOrUpdateDeviceSerialPort(AddOrUpdateDeviceSerialPortReq req) {
            DeviceSerialPortDTO deviceSerialPortDTO = req.DeviceSerialPortDTO;
            DeviceSerialPort deviceSerialPort = new();
            CommonUtils.ObjectConverter<DeviceSerialPortDTO, DeviceSerialPort>(deviceSerialPortDTO, deviceSerialPort);
            DeviceSerialPort? deviceSerialPortNew = _deviceSerialPortService.InsertOrUpdate(deviceSerialPort);
            if (deviceSerialPortNew != null) {
                deviceSerialPortDTO.id = deviceSerialPortNew.id;
            }

            return new() {
                DeviceSerialPortDTO = deviceSerialPortDTO,
            };
        }
        // 删除串口设备
        public DeleteDeviceSerialPortByIdsRsp DeleteDeviceSerialPort(DeleteDeviceSerialPortByIdsReq req) {
            int deletedRows = _deviceSerialPortService.DeleteByIds(req.Ids);

            DeleteDeviceSerialPortByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        #endregion

        #region 通讯设备相关
        // 查询通讯设备列表
        public QueryDeviceCommunicationListRsp QueryDeviceCommunicationList(QueryDeviceCommunicationListReq req) {
            List<DeviceCommunication> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_deviceCommunicationService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            // 如果是为了启动线程而查询则不需要考虑权限，一定要检查mac地址，并且被删掉的数据也要查询
            if (req.ForTask) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            // 不是为了线程查询，则需要考虑权限，并且不查询已被删除的数据
            else {
                sql += " and deleted = @deleted";
                parameters.Add("deleted", (int) YesOrNo.NO);
                // 不是管理员就需要检查mac地址
                if (role != null && role != Roles.DEVELOPER) {
                    sql += " and macs_id = @macs_id";
                    parameters.Add("macs_id", req.MacsId);
                }
            }
            deviceCategories = _deviceCommunicationService.FindBySql(sql, parameters);

            List<DeviceCommunicationDTO> deviceCommunicationDTOs = new();
            CommonUtils.ObjectConverter<DeviceCommunication, DeviceCommunicationDTO>(deviceCategories, deviceCommunicationDTOs);

            return new() {
                DeviceCommunicationDTOs = deviceCommunicationDTOs,
            };
        }
        // 新增或修改通讯设备
        public AddOrUpdateDeviceCommunicationRsp AddOrUpdateDeviceCommunication(AddOrUpdateDeviceCommunicationReq req) {
            DeviceCommunicationDTO deviceCommunicationDTO = req.DeviceCommunicationDTO;
            DeviceCommunication deviceCommunication = new();
            CommonUtils.ObjectConverter<DeviceCommunicationDTO, DeviceCommunication>(deviceCommunicationDTO, deviceCommunication);
            DeviceCommunication? deviceCommunicationNew = _deviceCommunicationService.InsertOrUpdate(deviceCommunication);
            if (deviceCommunicationNew != null) {
                deviceCommunicationDTO.id = deviceCommunicationNew.id;
            }

            return new() {
                DeviceCommunicationDTO = deviceCommunicationDTO,
            };
        }
        // 删除通讯设备
        public DeleteDeviceCommunicationByIdsRsp DeleteDeviceCommunication(DeleteDeviceCommunicationByIdsReq req) {
            int deletedRows = _deviceCommunicationService.DeleteByIds(req.Ids);

            DeleteDeviceCommunicationByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        #endregion

        #region IO设备相关
        // 查询IO设备列表
        public QueryDeviceIoListRsp QueryDeviceIoList(QueryDeviceIoListReq req) {
            List<DeviceIo> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_deviceIoService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            // 如果是为了启动线程而查询则不需要考虑权限，一定要检查mac地址，并且被删掉的数据也要查询
            if (req.ForTask) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            // 不是为了线程查询，则需要考虑权限，并且不查询已被删除的数据
            else {
                sql += " and deleted = @deleted";
                parameters.Add("deleted", (int) YesOrNo.NO);
                // 不是管理员就需要检查mac地址
                if (role != null && role != Roles.DEVELOPER) {
                    sql += " and macs_id = @macs_id";
                    parameters.Add("macs_id", req.MacsId);
                }
            }
            deviceCategories = _deviceIoService.FindBySql(sql, parameters);

            List<DeviceIoDTO> deviceIoDTOs = new();
            CommonUtils.ObjectConverter<DeviceIo, DeviceIoDTO>(deviceCategories, deviceIoDTOs);

            return new() {
                DeviceIoDTOs = deviceIoDTOs,
            };
        }
        // 新增或修改IO设备
        public AddOrUpdateDeviceIoRsp AddOrUpdateDeviceIo(AddOrUpdateDeviceIoReq req) {
            DeviceIoDTO deviceIoDTO = req.DeviceIoDTO;
            DeviceIo deviceIo = new();
            CommonUtils.ObjectConverter<DeviceIoDTO, DeviceIo>(deviceIoDTO, deviceIo);
            DeviceIo? deviceIoNew = _deviceIoService.InsertOrUpdate(deviceIo);
            if (deviceIoNew != null) {
                deviceIoDTO.id = deviceIoNew.id;
            }

            return new() {
                DeviceIoDTO = deviceIoDTO,
            };
        }
        // 删除IO设备
        public DeleteDeviceIoByIdsRsp DeleteDeviceIo(DeleteDeviceIoByIdsReq req) {
            int deletedRows = _deviceIoService.DeleteByIds(req.Ids);

            DeleteDeviceIoByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        #endregion

        #region 条码匹配规则相关
        // 查询条码匹配规则列表
        public QueryBarCodeMatchingRuleListRsp QueryBarCodeMatchingRuleList(QueryBarCodeMatchingRuleListReq req) {
            List<BarCodeMatchingRule> barCodeMatchingRule;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_barCodeMatchingRuleService.TableName} where deleted = @deleted";
            Dictionary<string, object> parameters = new();
            parameters.Add("deleted", (int) YesOrNo.NO);
            if (role != null && role != Roles.DEVELOPER) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            if (req.MissionId != null) {
                sql += $" and mission_id = @mission_id";
                parameters.Add("mission_id", req.MissionId);
            }
            barCodeMatchingRule = _barCodeMatchingRuleService.FindBySql(sql, parameters);

            List<BarCodeMatchingRuleDTO> barCodeMatchingRuleDTOs = new();
            CommonUtils.ObjectConverter<BarCodeMatchingRule, BarCodeMatchingRuleDTO>(barCodeMatchingRule, barCodeMatchingRuleDTOs);

            return new() {
                BarCodeMatchingRuleDTOs = barCodeMatchingRuleDTOs,
            };
        }
        // 新增或修改条码匹配规则
        public AddOrUpdateBarCodeMatchingRuleRsp AddOrUpdateBarCodeMatchingRule(AddOrUpdateBarCodeMatchingRuleReq req) {
            AddOrUpdateBarCodeMatchingRuleRsp rsp = new();
            BarCodeMatchingRuleDTO barCodeMatchingRuleDTO = req.BarCodeMatchingRuleDTO;
            BarCodeMatchingRule barCodeMatchingRule = new();
            CommonUtils.ObjectConverter<BarCodeMatchingRuleDTO, BarCodeMatchingRule>(barCodeMatchingRuleDTO, barCodeMatchingRule);
            BarCodeMatchingRule? barCodeMatchingRuleNew = _barCodeMatchingRuleService.InsertOrUpdate(barCodeMatchingRule);

            if (barCodeMatchingRuleNew != null) {
                barCodeMatchingRuleDTO.id = barCodeMatchingRuleNew.id;
                rsp.BarCodeMatchingRuleDTO = barCodeMatchingRuleDTO;
            } else {
                // 数据库操作失败
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"保存失败：数据库操作失败，请检查日志或联系管理员！";
                rsp.BarCodeMatchingRuleDTO = barCodeMatchingRuleDTO;
            }

            return rsp;
        }
        // 删除条码匹配规则
        public DeleteBarCodeMatchingRuleByIdsRsp DeleteBarCodeMatchingRule(DeleteBarCodeMatchingRuleByIdsReq req) {
            int deletedRows = _barCodeMatchingRuleService.DeleteByIds(req.Ids);

            DeleteBarCodeMatchingRuleByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        // 根据任务ID查找对应的条码匹配规则
        public FindBarCodeMatchingRulesByMissionIdRsp FindBarCodeMatchingRulesByMissionId(FindBarCodeMatchingRulesByMissionIdReq req) {
            string sql = $"select * from {_barCodeMatchingRuleService.TableName} where {_barCodeMatchingRuleService.ConditionWithoutUserId} and mission_id = @mission_id";
            Dictionary<string, object> parameters = new();
            parameters.Add("mission_id", req.MissionId);
            if (req.Type != null) {
                sql += " and type = @type";
                parameters.Add("type", req.Type);
            }

            List<BarCodeMatchingRule> barCodeMatchingRules = _barCodeMatchingRuleService.FindBySql(sql, parameters);
            List<BarCodeMatchingRuleDTO> barCodeMatchingRuleDTOs = new();
            CommonUtils.ObjectConverter<BarCodeMatchingRule, BarCodeMatchingRuleDTO>(barCodeMatchingRules, barCodeMatchingRuleDTOs);

            return new() {
                BarCodeMatchingRuleDTOs = barCodeMatchingRuleDTOs,
            };
        }
        #endregion

        #region Outer database config related
        // Query list
        public QueryOuterDatabaseConfigGlbListRsp QueryOuterDatabaseConfigGlbList(QueryOuterDatabaseConfigGlbListReq req) {
            List<OuterDatabaseConfigGlb> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_outerDatabaseConfigGlbService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            sql += " and deleted = @deleted";
            parameters.Add("deleted", (int) YesOrNo.NO);
            // Should check macs_id if user is not Developer
            if (role != null && role != Roles.DEVELOPER) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            deviceCategories = _outerDatabaseConfigGlbService.FindBySql(sql, parameters);

            List<OuterDatabaseConfigGlbDTO> outerDatabaseConfigGlbDTOs = new();
            CommonUtils.ObjectConverter<OuterDatabaseConfigGlb, OuterDatabaseConfigGlbDTO>(deviceCategories, outerDatabaseConfigGlbDTOs);

            return new() {
                OuterDatabaseConfigGlbDTOs = outerDatabaseConfigGlbDTOs,
            };
        }
        // Add or update
        public AddOrUpdateOuterDatabaseConfigGlbRsp AddOrUpdateOuterDatabaseConfigGlb(AddOrUpdateOuterDatabaseConfigGlbReq req) {
            OuterDatabaseConfigGlbDTO outerDatabaseConfigGlbDTO = req.OuterDatabaseConfigGlbDTO;
            OuterDatabaseConfigGlb outerDatabaseConfigGlb = new();
            CommonUtils.ObjectConverter<OuterDatabaseConfigGlbDTO, OuterDatabaseConfigGlb>(outerDatabaseConfigGlbDTO, outerDatabaseConfigGlb);
            OuterDatabaseConfigGlb? outerDatabaseConfigGlbNew = _outerDatabaseConfigGlbService.InsertOrUpdate(outerDatabaseConfigGlb);
            if (outerDatabaseConfigGlbNew != null) {
                outerDatabaseConfigGlbDTO.id = outerDatabaseConfigGlbNew.id;
            }

            return new() {
                OuterDatabaseConfigGlbDTO = outerDatabaseConfigGlbDTO,
            };
        }
        // Delete by ids
        public DeleteOuterDatabaseConfigGlbByIdsRsp DeleteOuterDatabaseConfigGlb(DeleteOuterDatabaseConfigGlbByIdsReq req) {
            int deletedRows = _outerDatabaseConfigGlbService.DeleteByIds(req.Ids);

            DeleteOuterDatabaseConfigGlbByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        // Find one for checking
        public FindOuterDatabaseConfigGlbForCheckingRsp FindOuterDatabaseConfigGlbForChecking(FindOuterDatabaseConfigGlbForCheckingReq req) {
            string sql = $"select * from {_outerDatabaseConfigGlbService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            sql += " and deleted = @deleted and id <> @id";
            parameters.Add("deleted", (int) YesOrNo.NO);
            parameters.Add("id", req.Id);

            sql += " and ((host = @host and port = @port and database_name = @database_name and database_type = @database_type) or workstation_name = @workstation_name)";
            parameters.Add("host", req.host);
            parameters.Add("port", req.port);
            parameters.Add("database_name", req.database_name);
            parameters.Add("database_type", req.database_type);
            parameters.Add("workstation_name", req.workstation_name);

            List<OuterDatabaseConfigGlb> outerDatabaseConfigGlbs = _outerDatabaseConfigGlbService.FindBySql(sql, parameters);
            List<OuterDatabaseConfigGlbDTO> dtos = new();
            CommonUtils.ObjectConverter<OuterDatabaseConfigGlb, OuterDatabaseConfigGlbDTO>(outerDatabaseConfigGlbs, dtos);

            FindOuterDatabaseConfigGlbForCheckingRsp rsp = new();
            rsp.outerDTOs.AddRange(dtos);
            return rsp;
        }

        // Outer database actions
        public AddDataToOuterDatabaseGlbRsp AddDataToOuterDatabaseGlb(AddDataToOuterDatabaseGlbReq req) {
            try {
                OuterDatabaseConfigGlbDTO configDto = req.OuterDatabaseConfigGlbDTO;
                MissionRecordDTO missionRecord = req.MissionRecordDTO;

                DbConnection? conn = DbConnector.GetOuterConnection(configDto);
                if (conn != null) {
                    string database = "aneng";
                    string tableName = $"tightening_data_glb_{configDto.workstation_name}";
                    if (configDto.database_type == (int) DBTypes.SQLSERVER) {
                        database = "dbo";
                    }
                    bool tableExists;
                    using (DbCommand cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT COUNT(1) FROM information_schema.tables WHERE table_schema=@db AND table_name=@name";
                        DbParameter dbParam = cmd.CreateParameter();
                        dbParam.ParameterName = "@db";
                        dbParam.Value = database;
                        cmd.Parameters.Add(dbParam);
                        DbParameter nameParam = cmd.CreateParameter();
                        nameParam.ParameterName = "@name";
                        nameParam.Value = tableName;
                        cmd.Parameters.Add(nameParam);
                        object? result = cmd.ExecuteScalar();
                        tableExists = result != null && Convert.ToInt32(result) > 0;
                    }
                    if (!tableExists) {
                        logger.Info($"Outer database[{tableName}] does not exsit, trying to create one...");

                        string fieldSql = "";
                        for (int i = 0; i < 50; i++) {
                            fieldSql += $"torque{i + 1} float NULL, angle{i + 1} float NULL, no{i + 1} int NULL, coords{i + 1} nvarchar(255) NULL, ";
                        }
                        string sqlCreate = @$"CREATE TABLE [{tableName}] (
                            [id] int IDENTITY(1,1) NOT NULL, 
                            Serial_Number nvarchar(255) NULL,
                            SoftwareVersion nvarchar(255) NULL,
                            Test_Date nvarchar(255) NULL,
                            Test_Time nvarchar(255) NULL,
                            Operator_Number nvarchar(255) NULL,
                            Model nvarchar(255) NULL,
                            Collect int DEFAULT 0 NULL,
                            Test_Result int NULL,
                            {fieldSql}
                            PRIMARY KEY CLUSTERED ([id])
                            WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON)
                        );";
                        logger.Info($"Sql = [{sqlCreate}]");

                        int result = _dapperDBService.ExecuteSql(conn, sqlCreate);
                        logger.Info($"Result of creation = [{result}]");
                    }

                    string sql = $"insert into {tableName}";
                    Dictionary<string, object?> parameters = new();
                    parameters.Add("Serial_Number", missionRecord.product_bar_code);
                    parameters.Add("Test_Date", missionRecord.create_time.ToString("yyyy-MM-dd"));
                    parameters.Add("Test_Time", missionRecord.create_time.ToString("HH:mm:ss"));
                    parameters.Add("Test_Result", missionRecord.mission_result);

                    List<OperationDataDTO> operationDataDTOs = req.OperationDataDTOs;
                    string dataSql = "";
                    string paramNamesSql = "";
                    for (int i = 0; i < operationDataDTOs.Count; i++) {
                        OperationDataDTO data = operationDataDTOs[i];

                        // Torque
                        dataSql += $", torque{i + 1}";
                        paramNamesSql += $", @torque{i + 1}";
                        parameters.Add($"torque{i + 1}", data.torque);

                        // Angle
                        dataSql += $", angle{i + 1}";
                        paramNamesSql += $", @angle{i + 1}";
                        parameters.Add($"angle{i + 1}", data.angle);

                        // No
                        dataSql += $", no{i + 1}";
                        paramNamesSql += $", @no{i + 1}";
                        parameters.Add($"no{i + 1}", data.bolt_serial_num);

                        // Coords
                        dataSql += $", coords{i + 1}";
                        paramNamesSql += $", @coords{i + 1}";
                        parameters.Add($"coords{i + 1}", data.arm_position);
                    }

                    sql += $"(Serial_Number, Test_Date, Test_Time, Test_Result{dataSql}) values (@Serial_Number, @Test_Date, @Test_Time, @Test_Result{paramNamesSql})";

                    return new(_dapperDBService.ExecuteSql(conn, sql, parameters));
                }
            } catch (Exception e) {
                logger.Error($"Error while inserting data into outer database, e = [{e}]");
            }
            return new(0);
        }
        #endregion

        #region Screw bit counter related
        // Find by mission id
        public FindScrewBitCounterByMissionIdRsp FindScrewBitCounterByMissionId(FindScrewBitCounterByMissionIdReq req) {
            string sql = $"select * from {_screwBitCounterService.TableName} where {_screwBitCounterService.ConditionWithoutUserId} and mission_id = @mission_id and mission_id != -1";
            Dictionary<string, object> parameters = new();
            parameters.Add("mission_id", req.MissionId);

            List<ScrewBitCounter> screwBitCounters = _screwBitCounterService.FindBySql(sql, parameters);
            List<ScrewBitCounterDTO> screwBitCounterDTOs = new();
            CommonUtils.ObjectConverter<ScrewBitCounter, ScrewBitCounterDTO>(screwBitCounters, screwBitCounterDTOs);

            return new() {
                ScrewBitCounterDTOs = screwBitCounterDTOs,
            };
        }
        // Add or update
        public AddOrUpdateScrewBitCounterRsp AddOrUpdateScrewBitCounter(AddOrUpdateScrewBitCounterReq req) {
            ScrewBitCounter screwBitCounter = new();
            CommonUtils.ObjectConverter<ScrewBitCounterDTO, ScrewBitCounter>(req.ScrewBitCounterDTO, screwBitCounter);

            screwBitCounter = _screwBitCounterService.InsertOrUpdate(screwBitCounter);
            ScrewBitCounterDTO screwBitCounterDTO = new();
            CommonUtils.ObjectConverter<ScrewBitCounter, ScrewBitCounterDTO>(screwBitCounter, screwBitCounterDTO);

            return new AddOrUpdateScrewBitCounterRsp(screwBitCounterDTO);
        }
        // Delete
        public DeleteScrewBitCounterRsp DeleteScrewBitCounter(DeleteScrewBitCounterReq req) {
            DeleteScrewBitCounterRsp rsp = new();
            ScrewBitCounter screwBitCounter = new();
            CommonUtils.ObjectConverter<ScrewBitCounterDTO, ScrewBitCounter>(req.ScrewBitCounterDTO, screwBitCounter);
            if (!_screwBitCounterService.DeleteEntity(screwBitCounter)) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = "Delete failed, don't know what happened.";
            }
            return rsp;
        }
        #endregion

        #region MatCodeMapWhyc related
        // Query List
        public QueryMatCodeMapWhycListRsp QueryMatCodeMapWhycList(QueryMatCodeMapWhycListReq req) {
            List<MatCodeMapWhyc> deviceCategories;

            Roles? role = SystemUtils.GetRoleNameByUserId(SystemUtils.LoggedUserId);
            string sql = $"select * from {_matCodeMapWhycService.TableName} where 1 = 1";
            Dictionary<string, object> parameters = new();
            sql += " and deleted = @deleted";
            parameters.Add("deleted", (int) YesOrNo.NO);
            // Need to check macs_id if role is not Admin
            if (role != null && role != Roles.DEVELOPER) {
                sql += " and macs_id = @macs_id";
                parameters.Add("macs_id", req.MacsId);
            }
            deviceCategories = _matCodeMapWhycService.FindBySql(sql, parameters);

            List<MatCodeMapWhycDTO> deviceIoDTOs = new();
            CommonUtils.ObjectConverter<MatCodeMapWhyc, MatCodeMapWhycDTO>(deviceCategories, deviceIoDTOs);

            return new() {
                MatCodeMapWhycDTOs = deviceIoDTOs,
            };
        }
        // Add or update
        public AddOrUpdateMatCodeMapWhycRsp AddOrUpdateMatCodeMapWhyc(AddOrUpdateMatCodeMapWhycReq req) {
            MatCodeMapWhycDTO deviceIoDTO = req.MatCodeMapWhycDTO;
            MatCodeMapWhyc deviceIo = new();
            CommonUtils.ObjectConverter<MatCodeMapWhycDTO, MatCodeMapWhyc>(deviceIoDTO, deviceIo);
            MatCodeMapWhyc? deviceIoNew = _matCodeMapWhycService.InsertOrUpdate(deviceIo);
            if (deviceIoNew != null) {
                deviceIoDTO.id = deviceIoNew.id;
            }

            return new() {
                MatCodeMapWhycDTO = deviceIoDTO,
            };
        }
        // Delete by ids
        public DeleteMatCodeMapWhycByIdsRsp DeleteMatCodeMapWhyc(DeleteMatCodeMapWhycByIdsReq req) {
            int deletedRows = _matCodeMapWhycService.DeleteByIds(req.Ids);

            DeleteMatCodeMapWhycByIdsRsp rsp = new();
            if (deletedRows < req.Ids.Count) {
                rsp.RsponseCode = HttpResponseCode.ERROR;
                rsp.RsponseMessage = $"删除失败！应该删除{req.Ids.Count}条数据，实际只删除了{deletedRows}条数据，请检查！";
            }
            return rsp;
        }
        // Find by mat code
        public FindMatCodeMapByMatCodeRsp FindMatCodeMapByMatCode(FindMatCodeMapByMatCodeReq req) {
            FindMatCodeMapByMatCodeRsp rsp = new();

            string sql = $"select * from {_matCodeMapWhycService.TableName} where {_matCodeMapWhycService.ConditionWithoutUserId} and mat_code = @mat_code";
            Dictionary<string, object> parameters = new();
            parameters.Add("mat_code", req.MatCode);

            List<MatCodeMapWhyc> matCodeMaps = _matCodeMapWhycService.FindBySql(sql, parameters);
            List<MatCodeMapWhycDTO> matCodeMapDTOs = new();
            CommonUtils.ObjectConverter<MatCodeMapWhyc, MatCodeMapWhycDTO>(matCodeMaps, matCodeMapDTOs);

            if (matCodeMapDTOs.Count > 0) {
                rsp.MatCodeMapWhycDTO = matCodeMapDTOs[0];
            }

            return rsp;
        }
        #endregion

        #region Private helpers
        private static string BuildPaginationClause(int page, int pageSize, int? afterId = null, string idColumn = "id", bool ascending = true, Dictionary<string, object>? parameters = null) {
            const string paginationParamKey = "_pagination_after_id";

            // Guard against invalid inputs
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;
            // int.MaxValue means "fetch all" (e.g. SCII daily production count) — bypass the UI pagination clamp
            if (pageSize > 1000 && pageSize != int.MaxValue) pageSize = 1000;
            if (string.IsNullOrWhiteSpace(idColumn) || !Regex.IsMatch(idColumn, @"^[a-zA-Z_][a-zA-Z0-9_]*(\.[a-zA-Z_][a-zA-Z0-9_]*)*$")) {
                SystemUtils.GetLogger(typeof(OperationGuidanceApis)).Warn($"BuildPaginationClause: invalid idColumn '{idColumn}', falling back to 'id'");
                idColumn = "id";
            }

            // Keyset pagination ignores `page` — warn if caller passes both
            if (afterId != null && page > 1) {
                SystemUtils.GetLogger(typeof(OperationGuidanceApis)).Warn($"BuildPaginationClause: page={page} ignored because afterId is set (keyset pagination)");
            }

            string dir = ascending ? "asc" : "desc";
            string op  = ascending ? ">"   : "<";

            DBTypes dbType = SystemUtils.GetDBTypes();

            if (afterId != null) {
                string afterIdLiteral;
                if (parameters != null) {
                    parameters[paginationParamKey] = afterId.Value;
                    afterIdLiteral = "@" + paginationParamKey;
                } else {
                    afterIdLiteral = afterId.Value.ToString();
                }

                switch (dbType) {
                    case DBTypes.SQLSERVER:
                        return $" and {idColumn} {op} {afterIdLiteral} order by {idColumn} {dir} offset 0 rows fetch next {pageSize} rows only";
                    case DBTypes.SQLITE:
                    case DBTypes.MYSQL:
                    default:
                        return $" and {idColumn} {op} {afterIdLiteral} order by {idColumn} {dir} limit {pageSize}";
                }
            }
            int offset = (page - 1) * pageSize;
            switch (dbType) {
                case DBTypes.SQLSERVER:
                    return $" order by {idColumn} {dir} offset {offset} rows fetch next {pageSize} rows only";
                case DBTypes.SQLITE:
                case DBTypes.MYSQL:
                default:
                    return $" order by {idColumn} {dir} limit {pageSize} offset {offset}";
            }
        }
        #endregion
    }
}
